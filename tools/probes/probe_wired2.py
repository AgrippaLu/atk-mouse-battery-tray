# -*- coding: utf-8 -*-
"""Try the 17-byte ATK A9 wired battery query (checksum 0x49) padded to 64 on each 0xFF05."""
import ctypes
import time
import test_protocol2 as tp

tp.setupapi.SetupDiGetClassDevsW.restype = ctypes.c_void_p
tp.hid.HidD_GetAttributes.argtypes = [ctypes.c_void_p, ctypes.c_void_p]

req = [0x08, 0x04] + [0x00] * 14 + [0x49]  # 17 bytes total
for path in tp.enum_hid():
    caps, attrs = tp.caps_of(path)
    if not caps or not attrs or attrs.VendorID != 0x373B:
        continue
    if caps.UsagePage != 0xFF05 or attrs.ProductID not in (0x1216, 0x1263):
        continue
    outlen = caps.OutputReportByteLength
    print("\n=== PID=%04X out=%d %s" % (attrs.ProductID, outlen, path), flush=True)
    h = tp.open_iface(path, tp.GENERIC_READ | tp.GENERIC_WRITE, True)
    if h == tp.INVALID_HANDLE_VALUE:
        print("  open failed err=%d" % ctypes.get_last_error(), flush=True)
        continue
    try:
        body = bytes(req + [0] * (outlen - len(req)))
        print("  send %s" % body[:17].hex(), flush=True)
        r, err = tp.wait_io(h, ctypes.create_string_buffer(body), outlen, True)
        print("  write len=%r err=%r" % (len(r) if r else None, err), flush=True)
        deadline = time.time() + 1.0
        while time.time() < deadline:
            r, err = tp.wait_io(h, ctypes.create_string_buffer(64), 64, False)
            if r is None:
                if err == "timeout":
                    continue
                print("  read err=%r" % (err,), flush=True)
                break
            print("  reply len=%d %s" % (len(r), r.hex()), flush=True)
    finally:
        tp.kernel32.CloseHandle(h)
