# -*- coding: utf-8 -*-
"""Try protocol-1 payload and several variants on every ATK 0xFF05 / 0xFFB1 output collection."""
import ctypes
import time
import test_protocol2 as tp

tp.setupapi.SetupDiGetClassDevsW.restype = ctypes.c_void_p
tp.hid.HidD_GetAttributes.argtypes = [ctypes.c_void_p, ctypes.c_void_p]

def show(label, path, payload, outlen, wait_ms):
    print("\n=== %s %s out=%d" % (label, path.split("#")[1] if "#" in path else path, outlen))
    h = tp.open_iface(path, tp.GENERIC_READ | tp.GENERIC_WRITE, True)
    if h == tp.INVALID_HANDLE_VALUE:
        print("  open failed err=%d" % ctypes.get_last_error())
        return
    try:
        body = bytes(payload + [0] * (outlen - len(payload)))
        r, err = tp.wait_io(h, ctypes.create_string_buffer(body), outlen, True)
        if err is not None:
            print("  write err=%r" % (err,))
        else:
            print("  write ok %d" % len(r))
        deadline = time.time() + wait_ms / 1000.0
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
    finally:
        tp.kernel32.CloseHandle(h)

targets = []
for path in tp.enum_hid():
    caps, attrs = tp.caps_of(path)
    if not caps or not attrs or attrs.VendorID != 0x373B:
        continue
    targets.append((path, attrs, caps))

print("targets:", len(targets), flush=True)
p1 = [0x08, 0x04] + [0x00] * 15 + [0x49]   # 18 bytes incl. report id, repo protocol 1
p1short = [0x08, 0x04] + [0x00] * 5 + [0x49]
for path, attrs, caps in targets:
    if caps.UsagePage == 0xFF05 and attrs.ProductID in (1216, 1263):
        show("P1 PID=%d" % attrs.ProductID, path, p1, 64, 900)
        show("P1short PID=%d" % attrs.ProductID, path, p1short, 64, 600)
