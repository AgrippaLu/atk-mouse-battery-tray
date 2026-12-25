"""Read-only HID probe: which wireless mouse/dongle exposes battery, and how.

Enumerates HID top-level collections via SetupAPI + hid.dll, prints VID/PID,
product string and capabilities, then tries to read HID 'Battery Strength'
(usage page 0x06 / usage 0x20) and dumps feature reports for vendor pages.

Nothing is written to any device.
"""
import ctypes
import ctypes.wintypes as wt
import sys

hid = ctypes.WinDLL("hid.dll", use_last_error=True)
setupapi = ctypes.WinDLL("setupapi.dll", use_last_error=True)
kernel32 = ctypes.WinDLL("kernel32.dll", use_last_error=True)

DIGCF_PRESENT = 0x02
DIGCF_DEVICEINTERFACE = 0x10
ERROR_NO_MORE_ITEMS = 259

GENERIC_READ = 0x80000000
GENERIC_WRITE = 0x40000000
FILE_SHARE_READ = 0x01
FILE_SHARE_WRITE = 0x02
OPEN_EXISTING = 3
INVALID_HANDLE_VALUE = ctypes.c_void_p(-1).value


class GUID(ctypes.Structure):
    _fields_ = [
        ("Data1", wt.DWORD),
        ("Data2", wt.WORD),
        ("Data3", wt.WORD),
        ("Data4", ctypes.c_ubyte * 8),
    ]


class SP_DEVICE_INTERFACE_DATA(ctypes.Structure):
    _fields_ = [
        ("cbSize", wt.DWORD),
        ("InterfaceClassGuid", GUID),
        ("Flags", wt.DWORD),
        ("Reserved", ctypes.c_void_p),
    ]


class HIDD_ATTRIBUTES(ctypes.Structure):
    _fields_ = [
        ("Size", wt.ULONG),
        ("VendorID", wt.USHORT),
        ("ProductID", wt.USHORT),
        ("VersionNumber", wt.USHORT),
    ]


class HIDP_CAPS(ctypes.Structure):
    _fields_ = [
        ("Usage", wt.USHORT),
        ("UsagePage", wt.USHORT),
        ("InputReportByteLength", wt.USHORT),
        ("OutputReportByteLength", wt.USHORT),
        ("FeatureReportByteLength", wt.USHORT),
        ("Reserved", wt.USHORT * 17),
        ("NumberLinkCollectionNodes", wt.USHORT),
        ("NumberInputButtonCaps", wt.USHORT),
        ("NumberInputValueCaps", wt.USHORT),
        ("NumberInputDataIndices", wt.USHORT),
        ("NumberOutputButtonCaps", wt.USHORT),
        ("NumberOutputValueCaps", wt.USHORT),
        ("NumberOutputDataIndices", wt.USHORT),
        ("NumberFeatureButtonCaps", wt.USHORT),
        ("NumberFeatureValueCaps", wt.USHORT),
        ("NumberFeatureDataIndices", wt.USHORT),
    ]


hid.HidD_GetHidGuid.argtypes = [ctypes.POINTER(GUID)]
hid.HidD_GetAttributes.argtypes = [wt.HANDLE, ctypes.POINTER(HIDD_ATTRIBUTES)]
hid.HidD_GetPreparsedData.argtypes = [wt.HANDLE, ctypes.POINTER(ctypes.c_void_p)]
hid.HidP_GetCaps.argtypes = [ctypes.c_void_p, ctypes.POINTER(HIDP_CAPS)]
hid.HidD_GetProductString.argtypes = [wt.HANDLE, ctypes.c_wchar_p, wt.ULONG]
hid.HidD_GetManufacturerString.argtypes = [wt.HANDLE, ctypes.c_wchar_p, wt.ULONG]
hid.HidD_GetSerialNumberString.argtypes = [wt.HANDLE, ctypes.c_wchar_p, wt.ULONG]
hid.HidD_GetFeature.argtypes = [wt.HANDLE, ctypes.c_void_p, wt.ULONG]
hid.HidD_FreePreparsedData.argtypes = [ctypes.c_void_p]

setupapi.SetupDiGetClassDevsW.argtypes = [
    ctypes.POINTER(GUID), wt.LPCWSTR, wt.HWND, wt.DWORD]
setupapi.SetupDiGetClassDevsW.restype = wt.HANDLE
setupapi.SetupDiEnumDeviceInterfaces.argtypes = [
    wt.HANDLE, ctypes.c_void_p, ctypes.POINTER(GUID), wt.DWORD,
    ctypes.POINTER(SP_DEVICE_INTERFACE_DATA)]
setupapi.SetupDiGetDeviceInterfaceDetailW.argtypes = [
    wt.HANDLE, ctypes.POINTER(SP_DEVICE_INTERFACE_DATA), ctypes.c_void_p,
    wt.DWORD, ctypes.POINTER(wt.DWORD), ctypes.c_void_p]
setupapi.SetupDiDestroyDeviceInfoList.argtypes = [wt.HANDLE]

kernel32.CreateFileW.argtypes = [
    wt.LPCWSTR, wt.DWORD, wt.DWORD, ctypes.c_void_p, wt.DWORD, wt.DWORD,
    wt.HANDLE]
kernel32.CreateFileW.restype = wt.HANDLE
kernel32.CloseHandle.argtypes = [wt.HANDLE]


def to_str(buf):
    if buf is None:
        return ""
    value = getattr(buf, "value", buf)
    if value is None:
        return ""
    return str(value).split("\x00")[0]


def enumerate_hid():
    guid = GUID()
    hid.HidD_GetHidGuid(ctypes.byref(guid))
    hdev = setupapi.SetupDiGetClassDevsW(
        ctypes.byref(guid), None, None, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE)
    if hdev == INVALID_HANDLE_VALUE:
        raise OSError(ctypes.get_last_error(), "SetupDiGetClassDevs failed")
    results = []
    try:
        index = 0
        while True:
            did = SP_DEVICE_INTERFACE_DATA()
            did.cbSize = ctypes.sizeof(did)
            ok = setupapi.SetupDiEnumDeviceInterfaces(
                hdev, None, ctypes.byref(guid), index, ctypes.byref(did))
            if not ok:
                err = ctypes.get_last_error()
                if err == ERROR_NO_MORE_ITEMS:
                    break
                raise OSError(err, "SetupDiEnumDeviceInterfaces failed")
            index += 1

            buf = ctypes.create_string_buffer(1024)
            need = wt.DWORD(0)
            cb = 8 if ctypes.sizeof(ctypes.c_void_p) == 8 else 6
            ctypes.memmove(buf, ctypes.byref(wt.DWORD(cb)), 4)
            if not setupapi.SetupDiGetDeviceInterfaceDetailW(
                    hdev, ctypes.byref(did), buf, 1024, ctypes.byref(need), None):
                continue
            path = buf[4:].decode("utf-16-le", "ignore").split("\x00")[0]
            results.append(path)
    finally:
        setupapi.SetupDiDestroyDeviceInfoList(hdev)
    return results


def describe(path):
    handle = kernel32.CreateFileW(
        path, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE, None,
        OPEN_EXISTING, 0, None)
    if handle == INVALID_HANDLE_VALUE:
        return {"path": path, "open_error": ctypes.get_last_error()}
    try:
        attrs = HIDD_ATTRIBUTES()
        attrs.Size = ctypes.sizeof(HIDD_ATTRIBUTES)
        hid.HidD_GetAttributes(handle, ctypes.byref(attrs))
        prod = ctypes.create_unicode_buffer(256)
        manu = ctypes.create_unicode_buffer(256)
        serial = ctypes.create_unicode_buffer(256)
        hid.HidD_GetProductString(handle, prod, 512)
        hid.HidD_GetManufacturerString(handle, manu, 512)
        hid.HidD_GetSerialNumberString(handle, serial, 512)

        preparsed = ctypes.c_void_p()
        caps = HIDP_CAPS()
        caps_ok = False
        if hid.HidD_GetPreparsedData(handle, ctypes.byref(preparsed)):
            if hid.HidP_GetCaps(preparsed, ctypes.byref(caps)) == 0x110000:
                caps_ok = True
            hid.HidD_FreePreparsedData(preparsed)

        info = {
            "path": path,
            "vid": attrs.VendorID,
            "pid": attrs.ProductID,
            "version": attrs.VersionNumber,
            "product": to_str(prod),
            "manufacturer": to_str(manu),
            "serial": to_str(serial),
            "caps_ok": caps_ok,
        }
        if caps_ok:
            info.update({
                "usage_page": caps.UsagePage,
                "usage": caps.Usage,
                "input_len": caps.InputReportByteLength,
                "output_len": caps.OutputReportByteLength,
                "feature_len": caps.FeatureReportByteLength,
                "n_feature_value_caps": caps.NumberFeatureValueCaps,
            })
        return info
    finally:
        kernel32.CloseHandle(handle)


def read_feature(path, report_id, length):
    handle = kernel32.CreateFileW(
        path, GENERIC_READ | GENERIC_WRITE,
        FILE_SHARE_READ | FILE_SHARE_WRITE, None, OPEN_EXISTING, 0, None)
    if handle == INVALID_HANDLE_VALUE:
        return None, ctypes.get_last_error()
    try:
        buf = ctypes.create_string_buffer(length)
        buf[0] = bytes([report_id])
        if hid.HidD_GetFeature(handle, buf, length):
            return bytes(buf.raw), 0
        return None, ctypes.get_last_error()
    finally:
        kernel32.CloseHandle(handle)


def main():
    paths = enumerate_hid()
    print("HID interfaces: %d" % len(paths))
    devices = []
    for p in paths:
        d = describe(p)
        devices.append(d)

    for d in devices:
        if "open_error" in d:
            continue
        print("\n- %04X:%04X  v%04X  %r  [%s]" % (
            d["vid"], d["pid"], d["version"], d["product"],
            d.get("manufacturer", "")))
        print("    path: %s" % d["path"])
        print("    serial=%r caps_ok=%s" % (d.get("serial", ""), d.get("caps_ok")))
        if d.get("caps_ok"):
            print("    UsagePage=0x%04X Usage=0x%04X in=%d out=%d feat=%d featCaps=%d" % (
                d["usage_page"], d["usage"], d["input_len"], d["output_len"],
                d["feature_len"], d["n_feature_value_caps"]))

    print("\n=== candidates (battery usage page 0x06 usage 0x20) ===")
    for d in devices:
        if d.get("caps_ok") and d["usage_page"] == 0x06 and d["usage"] == 0x20:
            print("  FOUND battery collection on %04X:%04X" % (d["vid"], d["pid"]))
            for rid in range(0, 4):
                data, err = read_feature(d["path"], rid, max(3, d["feature_len"]))
                if data:
                    print("    reportId=%d -> %s" % (rid, data.hex(" ")))
                else:
                    print("    reportId=%d -> err=%d" % (rid, err))

    print("\n=== feature reports for non-standard usage pages ===")
    for d in devices:
        if not d.get("caps_ok"):
            continue
        if d["usage_page"] in (0x01, 0x02, 0x06, 0x0C, 0x0D):
            continue
        if d["feature_len"] <= 0:
            continue
        print("\n  %04X:%04X usage=0x%04X/0x%04X feat_len=%d" % (
            d["vid"], d["pid"], d["usage_page"], d["usage"], d["feature_len"]))
        for rid in range(0, 6):
            data, err = read_feature(d["path"], rid, d["feature_len"])
            if data:
                print("    reportId=%d -> %s" % (rid, data.hex(" ")))
            else:
                print("    reportId=%d -> err=%d" % (rid, err))


if __name__ == "__main__":
    main()
