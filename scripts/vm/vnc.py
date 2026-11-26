"""Minimal RFB client for VMware's VNC server (RemoteDisplay.vnc.* in the .vmx, no password): keys, text, clicks and a screenshot.

Usage (host): python vnc.py <port> <command>...
  shot out.png            the screen as PNG (needs Pillow: run with the user's Python, not -I)
  key enter|esc|tab|win+r|ctrl+shift+esc|...   one key or chord
  type "text"             each character as its keysym (US layout assumed in the guest)
  click X Y [right]       move and click
  wait SECONDS
Commands run in order, e.g.: python vnc.py 5913 key enter wait 3 shot s.png
"""
import socket, struct, sys, time

KEYS = {'enter': 0xFF0D, 'esc': 0xFF1B, 'tab': 0xFF09, 'backspace': 0xFF08, 'space': 0x20, 'up': 0xFF52, 'down': 0xFF54,
        'left': 0xFF51, 'right': 0xFF53, 'win': 0xFFEB, 'ctrl': 0xFFE3, 'shift': 0xFFE1, 'alt': 0xFFE9, 'f5': 0xFFC2, 'f10': 0xFFC7, 'f12': 0xFFC9, 'f1': 0xFFBE,
        'delete': 0xFFFF, 'home': 0xFF50, 'end': 0xFF57}


class Rfb:
    def __init__(self, port):
        self.s = socket.create_connection(('127.0.0.1', port), timeout=20)
        self.s.recv(12)
        self.s.sendall(b'RFB 003.008\n')
        n = self.recv(1)[0]
        types = self.recv(n)
        if 1 not in types:
            raise SystemExit(f'no "None" security type offered: {list(types)}')
        self.s.sendall(b'\x01')
        if struct.unpack('>I', self.recv(4))[0] != 0:
            raise SystemExit('security handshake failed')
        self.s.sendall(b'\x01')  # shared
        self.w, self.h = struct.unpack('>HH', self.recv(4))
        self.recv(16)
        self.recv(struct.unpack('>I', self.recv(4))[0])
        # 32-bit true colour, little endian, BGRX
        self.s.sendall(struct.pack('>B3xBBBBHHHBBB3x', 0, 32, 24, 0, 1, 255, 255, 255, 16, 8, 0))
        self.s.sendall(struct.pack('>BxHi', 2, 1, 0))  # raw only

    def recv(self, n):
        b = b''
        while len(b) < n:
            c = self.s.recv(n - len(b))
            if not c:
                raise EOFError
            b += c
        return b

    def key(self, sym, down):
        self.s.sendall(struct.pack('>BBxxI', 4, 1 if down else 0, sym))

    def chord(self, name):
        syms = [KEYS[p] if p in KEYS else ord(p) for p in name.lower().split('+')]
        for k in syms:
            self.key(k, True); time.sleep(0.03)
        for k in reversed(syms):
            self.key(k, False); time.sleep(0.03)

    # VMware turns each keysym into the scancode of its key without Shift: shifted characters go as Shift + the base key (US).
    SHIFTED = dict(zip('~!@#$%^&*()_+{}|:"<>?', '`1234567890-=[]\\;\',./'))

    def text(self, t):
        for ch in t:
            if ch == '\n': base, shift = KEYS['enter'], False
            elif ch.isupper(): base, shift = ord(ch.lower()), True
            elif ch in self.SHIFTED: base, shift = ord(self.SHIFTED[ch]), True
            else: base, shift = ord(ch), False
            if shift: self.key(KEYS['shift'], True)
            self.key(base, True); self.key(base, False)
            if shift: self.key(KEYS['shift'], False)
            time.sleep(0.02)

    def click(self, x, y, right=False):
        mask = 4 if right else 1
        self.s.sendall(struct.pack('>BBHH', 5, 0, x, y)); time.sleep(0.1)
        self.s.sendall(struct.pack('>BBHH', 5, mask, x, y)); time.sleep(0.08)
        self.s.sendall(struct.pack('>BBHH', 5, 0, x, y))

    def shot(self, path):
        from PIL import Image
        self.s.sendall(struct.pack('>BBHHHH', 3, 0, 0, 0, self.w, self.h))
        img = Image.new('RGB', (self.w, self.h))
        got = 0
        while got < 1:
            t = self.recv(1)[0]
            if t != 0:  # bell / colour map / cut text: skip what we know
                if t == 2: continue
                if t == 3: self.recv(3); self.recv(struct.unpack('>I', self.recv(4))[0]); continue
                raise SystemExit(f'unexpected message {t}')
            self.recv(1)
            for _ in range(struct.unpack('>H', self.recv(2))[0]):
                x, y, w, h, enc = struct.unpack('>HHHHi', self.recv(12))
                if enc != 0:
                    raise SystemExit(f'encoding {enc}')
                data = self.recv(w * h * 4)
                img.paste(Image.frombuffer('RGB', (w, h), data, 'raw', 'BGRX', 0, 1), (x, y))
            got += 1
        img.save(path)


def main():
    r = Rfb(int(sys.argv[1]))
    a = sys.argv[2:]
    i = 0
    while i < len(a):
        c = a[i]
        if c == 'shot': r.shot(a[i + 1]); i += 2
        elif c == 'key': r.chord(a[i + 1]); i += 2
        elif c == 'type': r.text(a[i + 1]); i += 2
        elif c == 'wait': time.sleep(float(a[i + 1])); i += 2
        elif c == 'click':
            right = i + 3 < len(a) and a[i + 3] == 'right'
            r.click(int(a[i + 1]), int(a[i + 2]), right); i += 4 if right else 3
        else: raise SystemExit(f'unknown command {c}')
    print(f'ok {r.w}x{r.h}')


if __name__ == '__main__':
    main()
