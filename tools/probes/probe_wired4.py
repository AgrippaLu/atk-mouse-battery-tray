# -*- coding: utf-8 -*-
"""Retry BITMOUSE frames on wired 373B:1263 with variants for 15s."""
import ctypes
import time
import test_protocol2 as tp

def frame(target, cmd, zero_checksum=False):
    r = [0x00] * 64
    r[0] = 0x08
    r[2] = 0x72
    r[3] = 0x02
    r[5] = target
    r[6] = cmd
    r[7] = 0x01
    r[1] = 0x7D if zero_checksum else (sum(r[2:]) & 0xFF)
    return bytes(r)

for path in tp.enum_hid():
    caps, attrs = tp.caps_of(path)
    if not caps or not attrs or attrs.VendorID != 0x373B or attrs.ProductID != 0x1263 or caps.UsagePage != 0xFF05:
        continue
    print("=== %s" % path, flush=True)
    h = tp.open_iface(path, tp.GENERIC_READ | tp.GENERIC_WRITE, True)
    if h == tp.INVALID_HANDLE_VALUE:
        print("open failed", ctypes.get_last_error()); continue
    try:
        variants = [("t1-lev", 0x01, 0x07), ("t1-chg", 0x01, 0x0F), ("t0-lev", 0x00, 0x07), ("t1-lev-nochk", 0x01, 0x07)]
        start = time.time()
        i = 0
        while time.time() - start < 15.0:
            name, tgt, cmd = variants[i % len(variants)]
            body = frame(tgt, cmd, zero_checksum=(name.endswith("nochk")))
            r, err = tp.wait_io(h, ctypes.create_string_buffer(body), 64, True)
            printed = False
            t_end = time.time() + 0.35
            while time.time() < t_end:
                r2, err2 = tp.wait_io(h, ctypes.create_string_buffer(64), 64, False)
                if r2 is None:
                    if err2 == "timeout":
                        continue
                    print("  %s read err %r" % (name, err2), flush=True)
                    break
                printed = True
                print("  %s (t=%.1f) reply %s" % (name, time.time() - start, r2.hex()), flush=True)
            if not printed and i % 8 == 0:
                print("  %s (t=%.1f) no reply" % (name, time.time() - start), flush=True)
            i += 1
    finally:
        tp.kernel32.CloseHandle(h)
