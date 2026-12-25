# -*- coding: utf-8 -*-
"""Query level and charging flag on the wired 373B:1263 (target 0x00)."""
import ctypes
import time
import test_protocol2 as tp

def frame(target, cmd):
    r = [0x00] * 64
    r[0] = 0x08
    r[2] = 0x72
    r[3] = 0x02
    r[5] = target
    r[6] = cmd
    r[7] = 0x01
    r[1] = sum(r[2:]) & 0xFF
    return bytes(r)

def ask(h, target, cmd):
    body = frame(target, cmd)
    r, err = tp.wait_io(h, ctypes.create_string_buffer(body), 64, True)
    if err:
        return None
    end = time.time() + 1.0
    while time.time() < end:
        r2, err2 = tp.wait_io(h, ctypes.create_string_buffer(64), 64, False)
        if err2 == "timeout":
            continue
        if r2 is None:
            break
        if len(r2) > 7 and r2[0] == 0x08 and r2[1] == 0x72 and r2[5] == cmd:
            return r2
    return None

for path in tp.enum_hid():
    caps, attrs = tp.caps_of(path)
    if not caps or not attrs or attrs.VendorID != 0x373B or caps.UsagePage != 0xFF05:
        continue
    print("=== pid %04X %s" % (attrs.ProductID, path), flush=True)
    h = tp.open_iface(path, tp.GENERIC_READ | tp.GENERIC_WRITE, True)
    if h == tp.INVALID_HANDLE_VALUE:
        print("  open failed", ctypes.get_last_error()); continue
    try:
        tgt = 0x00 if attrs.ProductID == 0x1263 else 0x01
        for cmd in (0x07, 0x0F, 0x07):
            rep = ask(h, tgt, cmd)
            if rep is None:
                print("  cmd %02X -> no reply" % cmd, flush=True)
            else:
                print("  cmd %02X -> %s (value=%d)" % (cmd, rep[:10].hex(), rep[7]), flush=True)
    finally:
        tp.kernel32.CloseHandle(h)
