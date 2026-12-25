# -*- coding: utf-8 -*-
"""Probe ATK BITMOUSE level(0x07) and charging(0x0F) queries on wired 0x1263 and dongle 0x1216."""
import ctypes
import time
import test_protocol2 as tp

req_level = [0x08, 0x7D, 0x72, 0x02, 0x00, 0x01, 0x07, 0x01]
req_charge = [0x08, 0x85, 0x72, 0x02, 0x00, 0x01, 0x0F, 0x01]

for path in tp.enum_hid():
    caps, attrs = tp.caps_of(path)
    if not caps or not attrs or attrs.VendorID != 0x373B or caps.UsagePage != 0xFF05:
        continue
    print("\n=== PID=%04X in=%d out=%d %s" % (attrs.ProductID, caps.InputReportByteLength, caps.OutputReportByteLength, path), flush=True)
    h = tp.open_iface(path, tp.GENERIC_READ | tp.GENERIC_WRITE, True)
    if h == tp.INVALID_HANDLE_VALUE:
        print("  open failed err=%d" % ctypes.get_last_error(), flush=True)
        continue
    try:
        outlen = caps.OutputReportByteLength
        for name, req in (("level", req_level), ("charging", req_charge), ("level-again", req_level)):
            body = bytes(req + [0] * (outlen - len(req)))
            print("  send %s: %s" % (name, body[:8].hex()), flush=True)
            r, err = tp.wait_io(h, ctypes.create_string_buffer(body), outlen, True)
            print("  write len=%r err=%r" % (len(r) if r else None, err), flush=True)
            end = time.time() + 2.0
            got = 0
            while time.time() < end:
                r, err = tp.wait_io(h, ctypes.create_string_buffer(64), 64, False)
                if r is None:
                    if err == "timeout":
                        continue
                    print("  read err=%r" % (err,), flush=True)
                    break
                got += 1
                print("  reply len=%d %s" % (len(r), r.hex()), flush=True)
            print("  got=%d" % got, flush=True)
    finally:
        tp.kernel32.CloseHandle(h)
