"""Read-only HID descriptor dump: shows which usages exist on the mouse dongle.

For every HID collection it prints the top-level usage and, for the vendor
collections, the parsed value capabilities (usage id, bit size, logical
range, report id, bit offset). This is how we find the battery field without
sending any command to the device.
"""
import ctypes
import ctypes.wintypes as wt

hid = ctypes.WinDLL("hid.dll", use_last_error=True)
setupapi = ctypes.WinDLL("setupapi.dll", use_last_error=True)
kernel32 = ctypes.WinDLL("kernel32.dll", use_last_error=True)

DIGCF_PRESENT = 0x02
DIGCF_DEVICEINTERFACE = 0x10
GENERIC_READ = 0x80000000
FILE_SHARE_READ = 0x01
FILE_SHARE_WRITE = 0x02
OPEN_EXISTING = 3
INVALID_HANDLE_VALUE = ctypes.c_void_p(-1).value

HIDP_INPUT = 0
HIDP_OUTPUT = 1
HIDP_FEATURE = 2


class GUID(ctypes.Structure):
    _fields_ = [("Data1", wt.DWORD), ("Data2", wt.WORD), ("Data3", wt.WORD),
                ("Data4", ctypes.c_ubyte * 8)]


class SP_DEVICE_INTERFACE_DATA(ctypes.Structure):
    _fields_ = [("cbSize", wt.DWORD), ("InterfaceClassGuid", GUID),
                ("Flags", wt.DWORD), ("Reserved", ctypes.c_void_p)]


class HIDD_ATTRIBUTES(ctypes.Structure):
    _fields_ = [("Size", wt.ULONG), ("VendorID", wt.USHORT),
                ("ProductID", wt.USHORT), ("VersionNumber", wt.USHORT)]


class HIDP_CAPS(ctypes.Structure):
    _fields_ = [
        ("Usage", wt.USHORT), ("UsagePage", wt.USHORT),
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


class _Range(ctypes.Structure):
    _fields_ = [("UsageMin", wt.USHORT), ("UsageMax", wt.USHORT),
                ("StringMin", wt.USHORT), ("StringMax", wt.USHORT),
                ("DesignatorMin", wt.USHORT), ("DesignatorMax", wt.USHORT),
                ("DataIndexMin", wt.USHORT), ("DataIndexMax", wt.USHORT)]


class _NotRange(ctypes.Structure):
    _fields_ = [("Usage", wt.USHORT), ("Reserved1", wt.USHORT),
                ("StringIndex", wt.USHORT), ("Reserved2", wt.USHORT),
                ("DesignatorIndex", wt.USHORT), ("Reserved3", wt.USHORT),
                ("DataIndex", wt.USHORT), ("Reserved4", wt.USHORT)]


class _Union(ctypes.Union):
    _fields_ = [("Range", _Range), ("NotRange", _NotRange)]


class HIDP_VALUE_CAPS(ctypes.Structure):
    _fields_ = [
        ("UsagePage", wt.USHORT), ("ReportID", ctypes.c_ubyte),
        ("IsAlias", ctypes.c_ubyte), ("BitField", wt.USHORT),
        ("LinkCollection", wt.USHORT), ("LinkUsage", wt.USHORT),
        ("LinkUsagePage", wt.USHORT), ("IsRange", ctypes.c_ubyte),
        ("IsStringRange", ctypes.c_ubyte), ("IsDesignatorRange", ctypes.c_ubyte),
        ("IsAbsolute", ctypes.c_ubyte), ("HasNull", ctypes.c_ubyte),
        ("Reserved", ctypes.c_ubyte), ("BitSize", wt.USHORT),
        ("ReportCount", wt.USHORT), ("Reserved2", wt.USHORT * 5),
        ("UnitsExp", wt.ULONG), ("Units", wt.ULONG),
        ("LogicalMin", wt.LONG), ("LogicalMax", wt.LONG),
        ("PhysicalMin", wt.LONG), ("PhysicalMax", wt.LONG),
        ("u", _Union),
    ]


hid.HidD_GetHidGuid.argtypes = [ctypes.POINTER(GUID)]
hid.HidD_GetAttributes.argtypes = [wt.HANDLE, ctypes.POINTER(HIDD_ATTRIBUTES)]
hid.HidD_GetPreparsedData.argtypes = [wt.HANDLE, ctypes.POINTER(ctypes.c_void_p)]
hid.HidP_GetCaps.argtypes = [ctypes.c_void_p, ctypes.POINTER(HIDP_CAPS)]
hid.HidP_GetValueCaps.argtypes = [ctypes.c_int, ctypes.c_void_p,
                                  ctypes.POINTER(wt.USHORT), ctypes.c_void_p]
hid.HidD_GetProductString.argtypes = [wt.HANDLE, ctypes.c_wchar_p, wt.ULONG]
hid.HidD_FreePreparsedData.argtypes = [ctypes.c_void_p]
setupapi.SetupDiGetClassDevsW.argtypes = [ctypes.POINTER(GUID), wt.LPCWSTR,
                                          wt.HWND, wt.DWORD]
setupapi.SetupDiGetClassDevsW.restype = wt.HANDLE
setupapi.SetupDiEnumDeviceInterfaces.argtypes = [wt.HANDLE, ctypes.c_void_p,
                                                 ctypes.POINTER(GUID), wt.DWORD,
                                                 ctypes.POINTER(SP_DEVICE_INTERFACE_DATA)]
setupapi.SetupDiGetDeviceInterfaceDetailW.argtypes = [wt.HANDLE,
                                                      ctypes.POINTER(SP_DEVICE_INTERFACE_DATA),
                                                      ctypes.c_void_p, wt.DWORD,
                                                      ctypes.POINTER(wt.DWORD),
                                                      ctypes.c_void_p]
setupapi.SetupDiDestroyDeviceInfoList.argtypes = [wt.HANDLE]
kernel32.CreateFileW.argtypes = [wt.LPCWSTR, wt.DWORD, wt.DWORD, ctypes.c_void_p,
                                 wt.DWORD, wt.DWORD, wt.HANDLE]
kernel32.CreateFileW.restype = wt.HANDLE
kernel32.CloseHandle.argtypes = [wt.HANDLE]

assert ctypes.sizeof(HIDP_VALUE_CAPS) == 72, ctypes.sizeof(HIDP_VALUE_CAPS)


def enumerate_hid():
    guid = GUID()
    hid.HidD_GetHidGuid(ctypes.byref(guid))
    hdev = setupapi.SetupDiGetClassDevsW(
        ctypes.byref(guid), None, None, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE)
    paths = []
    try:
        index = 0
        while True:
            did = SP_DEVICE_INTERFACE_DATA()
            did.cbSize = ctypes.sizeof(did)
            if not setupapi.SetupDiEnumDeviceInterfaces(
                    hdev, None, ctypes.byref(guid), index, ctypes.byref(did)):
                break
            index += 1
            buf = ctypes.create_string_buffer(1024)
            cb = 8 if ctypes.sizeof(ctypes.c_void_p) == 8 else 6
            ctypes.memmove(buf, ctypes.byref(wt.DWORD(cb)), 4)
            need = wt.DWORD(0)
            if setupapi.SetupDiGetDeviceInterfaceDetailW(
                    hdev, ctypes.byref(did), buf, 1024, ctypes.byref(need), None):
                paths.append(buf[4:].decode("utf-16-le", "ignore").split("\x00")[0])
    finally:
        setupapi.SetupDiDestroyDeviceInfoList(hdev)
    return paths


def value_caps(preparsed, report_type):
    count = wt.USHORT(64)
    buf = (HIDP_VALUE_CAPS * 64)()
    if not hid.HidP_GetValueCaps(report_type, ctypes.byref(buf),
                                 ctypes.byref(count), preparsed):
        return []
    out = []
    for i in range(count.value):
        c = buf[i]
        usage = c.u.Range.UsageMin if c.IsRange else c.u.NotRange.Usage
        out.append({
            "usage_page": c.UsagePage, "usage": usage,
            "report_id": c.ReportID, "bit_size": c.BitSize,
            "count": c.ReportCount, "logical_max": c.LogicalMax,
            "logical_min": c.LogicalMin, "is_range": bool(c.IsRange),
        })
    return out


def main():
    for path in enumerate_hid():
        handle = kernel32.CreateFileW(
            path, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE, None,
            OPEN_EXISTING, 0, None)
        if handle == INVALID_HANDLE_VALUE:
            continue
        try:
            attrs = HIDD_ATTRIBUTES()
            attrs.Size = ctypes.sizeof(HIDD_ATTRIBUTES)
            hid.HidD_GetAttributes(handle, ctypes.byref(attrs))
            if (attrs.VendorID, attrs.ProductID) not in ((0x373B, 0x1216), (0x3654, 0x4255)):
                continue
            prod = ctypes.create_unicode_buffer(256)
            hid.HidD_GetProductString(handle, prod, 512)
            preparsed = ctypes.c_void_p()
            caps = HIDP_CAPS()
            if not hid.HidD_GetPreparsedData(handle, ctypes.byref(preparsed)):
                continue
            try:
                hid.HidP_GetCaps(preparsed, ctypes.byref(caps))
                print("\n=== %04X:%04X %r" % (attrs.VendorID, attrs.ProductID, prod.value))
                print("    top: page=0x%04X usage=0x%04X in=%d out=%d feat=%d" % (
                    caps.UsagePage, caps.Usage, caps.InputReportByteLength,
                    caps.OutputReportByteLength, caps.FeatureReportByteLength))
                print("    " + path)
                for name, rt in (("input", HIDP_INPUT), ("output", HIDP_OUTPUT),
                                 ("feature", HIDP_FEATURE)):
                    caps_list = value_caps(preparsed, rt)
                    if not caps_list:
                        continue
                    print("    %s value caps (%d):" % (name, len(caps_list)))
                    for c in caps_list:
                        print("      page=0x%04X usage=0x%04X rid=%d bits=%d cnt=%d log=[%d..%d]%s" % (
                            c["usage_page"], c["usage"], c["report_id"], c["bit_size"],
                            c["count"], c["logical_min"], c["logical_max"],
                            " RANGE" if c["is_range"] else ""))
            finally:
                hid.HidD_FreePreparsedData(preparsed)
        finally:
            kernel32.CloseHandle(handle)


if __name__ == "__main__":
    main()
