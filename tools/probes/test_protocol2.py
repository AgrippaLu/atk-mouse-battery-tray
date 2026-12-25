# -*- coding: utf-8 -*-
"""Test the ATK/VXE protocol-2 battery query against the HID 0xFF05 collection.

Read-only except for sending one documented status query.
"""
import ctypes
import sys
import time
from ctypes import wintypes

kernel32 = ctypes.WinDLL("kernel32", use_last_error=True)
hid = ctypes.WinDLL("hid", use_last_error=True)
setupapi = ctypes.WinDLL("setupapi", use_last_error=True)

GENERIC_READ = 0x80000000
GENERIC_WRITE = 0x40000000
FILE_SHARE_READ = 0x00000001
FILE_SHARE_WRITE = 0x00000002
OPEN_EXISTING = 3
FILE_FLAG_OVERLAPPED = 0x40000000
ERROR_IO_PENDING = 997
DIGCF_PRESENT = 0x02
DIGCF_DEVICEINTERFACE = 0x10
INVALID_HANDLE_VALUE = ctypes.c_void_p(-1).value


class GUID(ctypes.Structure):
    _fields_ = [
        ("Data1", ctypes.c_ulong),
        ("Data2", ctypes.c_ushort),
        ("Data3", ctypes.c_ushort),
        ("Data4", ctypes.c_ubyte * 8),
    ]


class SP_DEVICE_INTERFACE_DATA(ctypes.Structure):
    _fields_ = [
        ("cbSize", wintypes.DWORD),
        ("InterfaceClassGuid", GUID),
        ("Flags", wintypes.DWORD),
        ("Reserved", ctypes.POINTER(ctypes.c_ulong)),
    ]


class HIDD_ATTRIBUTES(ctypes.Structure):
    _fields_ = [
        ("Size", ctypes.c_ulong),
        ("VendorID", ctypes.c_ushort),
        ("ProductID", ctypes.c_ushort),
        ("VersionNumber", ctypes.c_ushort),
    ]


class HIDP_CAPS(ctypes.Structure):
    _fields_ = [
        ("Usage", ctypes.c_ushort),
        ("UsagePage", ctypes.c_ushort),
        ("InputReportByteLength", ctypes.c_ushort),
        ("OutputReportByteLength", ctypes.c_ushort),
        ("FeatureReportByteLength", ctypes.c_ushort),
        ("Reserved", ctypes.c_ushort * 17),
        ("NumberLinkCollectionNodes", ctypes.c_ushort),
        ("NumberInputButtonCaps", ctypes.c_ushort),
        ("NumberInputValueCaps", ctypes.c_ushort),
        ("NumberInputDataIndices", ctypes.c_ushort),
        ("NumberOutputButtonCaps", ctypes.c_ushort),
        ("NumberOutputValueCaps", ctypes.c_ushort),
        ("NumberOutputDataIndices", ctypes.c_ushort),
        ("NumberFeatureButtonCaps", ctypes.c_ushort),
        ("NumberFeatureValueCaps", ctypes.c_ushort),
        ("NumberFeatureDataIndices", ctypes.c_ushort),
    ]


class OVERLAPPED(ctypes.Structure):
    _fields_ = [
        ("Internal", ctypes.POINTER(ctypes.c_ulong)),
        ("InternalHigh", ctypes.POINTER(ctypes.c_ulong)),
        ("Offset", wintypes.DWORD),
        ("OffsetHigh", wintypes.DWORD),
        ("hEvent", wintypes.HANDLE),
    ]


HID_GUID = GUID(0x4D1E55B2, 0xF16F, 0x11CF,
                (ctypes.c_ubyte * 8)(0x88, 0xCB, 0x00, 0x11, 0x11, 0x00, 0x00, 0x30))

setupapi.SetupDiGetClassDevsW.restype = wintypes.HANDLE
setupapi.SetupDiGetClassDevsW.argtypes = [ctypes.POINTER(GUID), wintypes.LPCWSTR,
                                          wintypes.HWND, wintypes.DWORD]
setupapi.SetupDiEnumDeviceInterfaces.argtypes = [wintypes.HANDLE, ctypes.c_void_p,
                                                 ctypes.POINTER(GUID), wintypes.DWORD,
                                                 ctypes.POINTER(SP_DEVICE_INTERFACE_DATA)]
setupapi.SetupDiGetDeviceInterfaceDetailW.argtypes = [wintypes.HANDLE,
                                                      ctypes.POINTER(SP_DEVICE_INTERFACE_DATA),
                                                      ctypes.c_void_p, wintypes.DWORD,
                                                      ctypes.POINTER(wintypes.DWORD),
                                                      ctypes.c_void_p]
hid.HidD_GetPreparsedData.argtypes = [wintypes.HANDLE, ctypes.POINTER(ctypes.c_void_p)]
hid.HidP_GetCaps.argtypes = [ctypes.c_void_p, ctypes.POINTER(HIDP_CAPS)]
hid.HidD_FreePreparsedData.argtypes = [ctypes.c_void_p]

kernel32.CloseHandle.argtypes = [wintypes.HANDLE]
kernel32.CloseHandle.restype = wintypes.BOOL
kernel32.CreateFileW.restype = wintypes.HANDLE
kernel32.CreateFileW.argtypes = [wintypes.LPCWSTR, wintypes.DWORD, wintypes.DWORD,
                                 ctypes.c_void_p, wintypes.DWORD, wintypes.DWORD,
                                 wintypes.HANDLE]


def open_iface(path, access, overlapped):
    flags = FILE_FLAG_OVERLAPPED if overlapped else 0
    return kernel32.CreateFileW(path, access, FILE_SHARE_READ | FILE_SHARE_WRITE,
                                None, OPEN_EXISTING, flags, None)


def enum_hid():
    out = []
    hdev = setupapi.SetupDiGetClassDevsW(ctypes.byref(HID_GUID), None, None,
                                         DIGCF_PRESENT | DIGCF_DEVICEINTERFACE)
    if hdev == INVALID_HANDLE_VALUE:
        raise OSError("SetupDiGetClassDevs failed")
    idx = 0
    while True:
        did = SP_DEVICE_INTERFACE_DATA()
        did.cbSize = ctypes.sizeof(did)
        if not setupapi.SetupDiEnumDeviceInterfaces(hdev, None, ctypes.byref(HID_GUID),
                                                    idx, ctypes.byref(did)):
            break
        idx += 1
        need = wintypes.DWORD(0)
        setupapi.SetupDiGetDeviceInterfaceDetailW(hdev, ctypes.byref(did), None, 0,
                                                  ctypes.byref(need), None)
        buf = ctypes.create_string_buffer(need.value)
        ctypes.cast(buf, ctypes.POINTER(wintypes.DWORD))[0] = 8
        if not setupapi.SetupDiGetDeviceInterfaceDetailW(hdev, ctypes.byref(did), buf,
                                                         need.value, ctypes.byref(need), None):
            continue
        path = ctypes.wstring_at(ctypes.addressof(buf) + 4)
        out.append(path)
    kernel32.CloseHandle(hdev)
    return out


def caps_of(path):
    h = open_iface(path, 0, False)
    if h == INVALID_HANDLE_VALUE:
        return None, None
    try:
        pp = ctypes.c_void_p()
        if not hid.HidD_GetPreparsedData(h, ctypes.byref(pp)):
            return None, None
        try:
            caps = HIDP_CAPS()
            if hid.HidP_GetCaps(pp, ctypes.byref(caps)) != 0x110000:
                return None, None
            attrs = HIDD_ATTRIBUTES()
            attrs.Size = ctypes.sizeof(attrs)
            hid.HidD_GetAttributes(h, ctypes.byref(attrs))
            return caps, attrs
        finally:
            hid.HidD_FreePreparsedData(pp)
    finally:
        kernel32.CloseHandle(h)


def wait_io(h, buf, size, is_write):
    ev = kernel32.CreateEventW(None, True, False, None)
    ov = OVERLAPPED()
    ov.hEvent = ev
    read = wintypes.DWORD(0)
    if is_write:
        ok = kernel32.WriteFile(h, buf, size, ctypes.byref(read), ctypes.byref(ov))
    else:
        ok = kernel32.ReadFile(h, buf, size, ctypes.byref(read), ctypes.byref(ov))
    if not ok and ctypes.get_last_error() != ERROR_IO_PENDING:
        err = ctypes.get_last_error()
        kernel32.CloseHandle(ev)
        return None, err
    w = kernel32.WaitForSingleObject(ev, 400)
    if w != 0:
        kernel32.CancelIo(h)
        kernel32.CloseHandle(ev)
        return None, "timeout"
    n = wintypes.DWORD(0)
    if not kernel32.GetOverlappedResult(h, ctypes.byref(ov), ctypes.byref(n), False):
        err = ctypes.get_last_error()
        kernel32.CloseHandle(ev)
        return None, err
    kernel32.CloseHandle(ev)
    return bytes(buf.raw[:n.value]), None


def main():
    target = None
    for path in enum_hid():
        caps, attrs = caps_of(path)
        if not caps:
            continue
        if attrs and attrs.VendorID != 0x373B:
            continue
        print("VID=%04X PID=%04X page=0x%04X usage=0x%04X in=%d out=%d feat=%d"
              % (attrs.VendorID, attrs.ProductID, caps.UsagePage, caps.Usage,
                 caps.InputReportByteLength, caps.OutputReportByteLength,
                 caps.FeatureReportByteLength))
        if caps.UsagePage == 0xFF05 and caps.OutputReportByteLength >= 8:
            target = path
    if not target:
        print("no 0xFF05 collection found")
        return 2
    print("using:", target)

    h = open_iface(target, GENERIC_READ | GENERIC_WRITE, True)
    if h == INVALID_HANDLE_VALUE:
        print("open failed, err=%d" % ctypes.get_last_error())
        return 3
    try:
        payload = [0x7D, 0x72, 0x02, 0x00, 0x01, 0x07, 0x01]
        for attempt in range(3):
            body = bytes([0x08] + payload + [0] * (64 - 1 - len(payload)))
            r, err = wait_io(h, ctypes.create_string_buffer(body), 64, True)
            print("attempt %d write -> %r err=%r" % (attempt + 1, r, err))
            deadline = time.time() + 0.8
            while time.time() < deadline:
                r, err = wait_io(h, ctypes.create_string_buffer(64), 64, False)
                if r is None:
                    if err == "timeout":
                        continue
                    print("  read err=%r" % (err,))
                    break
                print("  reply len=%d %s" % (len(r), r.hex()))
                if len(r) > 7 and r[0] == 0x08 and r[1] == 0x72:
                    print("  BATTERY = %d%%" % r[7])
                    return 0
            time.sleep(0.05)
    finally:
        kernel32.CloseHandle(h)
    print("no valid reply")
    return 1


if __name__ == "__main__":
    sys.exit(main())
