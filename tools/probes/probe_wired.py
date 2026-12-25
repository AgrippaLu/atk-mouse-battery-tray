# -*- coding: utf-8 -*-
"""Query every ATK HID collection (0xFF05) with the protocol-2 battery request."""
import ctypes
import time
import test_protocol2 as tp

tp.setupapi.SetupDiGetClassDevsW.restype = ctypes.c_void_p
tp.hid.HidD_GetAttributes.argtypes = [ctypes.c_void_p, ctypes.c_void_p]

targets = []
for path in tp.enum_hid():
    caps, attrs = tp.caps_of(path)
    if not caps or not attrs or attrs.VendorID != 0x373B:
        continue
    if caps.UsagePage == 0xFF05 and caps.OutputReportByteLength >= 8:
        targets.append((path, attrs, caps))

print("targets:", len(targets))
for path, attrs, caps in targets:
    label = "%04X:%04X page=0x%04X out=%d %s" % (
        attrs.VendorID, attrs.ProductID, caps.UsagePage,
        caps.OutputReportByteLength, path.split("#")[1] if "#" in path else path)
    print("\n=== " + label)
    h = tp.open_iface(path, tp.GENERIC_READ | tp.GENERIC_WRITE, True)
    if h == tp.INVALID_HANDLE_VALUE:
        print("open failed err=%d" % ctypes.get_last_error())
        continue
    try:
        payload = [0x7D, 0x72, 0x02, 0x00, 0x01, 0x07, 0x01]
        for attempt in range(2):
            body = bytes([0x08] + payload + [0] * (64 - 1 - len(payload)))
            r, err = tp.wait_io(h, ctypes.create_string_buffer(body), 64, True)
            if err is not None:
                print("  write err=%r" % (err,))
                break
            print("  write ok (%d bytes), attempt %d" % (len(r), attempt + 1))
            deadline = time.time() + 0.9
            got = 0
            while time.time() < deadline:
                r, err = tp.wait_io(h, ctypes.create_string_buffer(64), 64, False)
                if r is None:
                    if err == "timeout":
                        continue
                    print("  read err=%r" % (err,))
                    break
                got += 1
                print("  reply len=%d %s" % (len(r), r.hex()))
            if got == 0:
                print("  (no reply)")
            time.sleep(0.05)
    finally:
        tp.kernel32.CloseHandle(h)
