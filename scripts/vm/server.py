# Host side of the VM command channel (developer tool; test VMs only).
#
# Listens ONLY on the VMnet8 address (default 192.168.235.1, override with KOSVM_BIND; it must be a private IPv4 address that
# belongs to this PC, never 0.0.0.0 / :: / loopback / a public one) and answers only requests that carry the token in an
# "X-Token" header (compared in constant time). The queue, the results, the uploads and the token live in a STATE folder that
# must be OUTSIDE this repository (KOSVM_STATE, default ~/Documents/KOS-private/vm): the server refuses to start otherwise.
# The guest only ever runs what a job file in STATE/queue says; the server never builds a command of its own.
#
#   GET  /a             -> bootstrap.ps1 for a new VM (installs and starts the guest agent), token and address filled in
#   GET  /agent         -> agent.ps1, token and address filled in
#   GET  /next          -> next queued job ("id\n" + script) or 204
#   POST /result?id=    -> job output
#   GET  /f/<name>      -> file from STATE/files
#   POST /up?name=      -> saves a file to STATE/uploads
#   POST /hb            -> STATE/heartbeat.txt
import hmac
import http.server
import ipaddress
import os
import pathlib
import re
import secrets
import socket
import subprocess
import sys
import urllib.parse

ROOT = pathlib.Path(__file__).resolve().parent
REPO = ROOT.parent.parent
STATE = pathlib.Path(os.environ.get("KOSVM_STATE") or (pathlib.Path.home() / "Documents" / "KOS-private" / "vm")).resolve()

BIND = os.environ.get("KOSVM_BIND", "192.168.235.1")
PORT = int(os.environ.get("KOSVM_PORT", "8765"))
MAX_UPLOAD = 64 * 1024 * 1024
JOB_ID = re.compile(r"[0-9A-Za-z_-]{1,64}")  # always used with fullmatch: "$" would also accept a trailing newline


def check_state():
    if STATE == REPO or REPO in STATE.parents:
        sys.exit(f"refusing to use {STATE} as the state folder: it is inside the repository (the token and the queue must never be committed). Set KOSVM_STATE.")
    for d in ("queue", "results", "files", "uploads"):
        (STATE / d).mkdir(parents=True, exist_ok=True)


def check_bind(text):
    ip = ipaddress.ip_address(text)
    if ip.version != 4 or ip.is_unspecified or ip.is_loopback or not ip.is_private:
        sys.exit(f"refusing to listen on {text}: it must be the VMnet8 address (a private IPv4, e.g. 192.168.235.1)")
    # Binding to an address that is not on this PC would fail anyway; say why instead of a socket error.
    probe = socket.socket()
    try:
        probe.bind((str(ip), 0))
    except OSError:
        sys.exit(f"{text} is not an address of this PC (is VMware's VMnet8 adapter up?)")
    finally:
        probe.close()
    # The README promises "VMnet8 only": a private address of the home LAN would pass the checks above, so ask Windows which adapter owns it.
    if os.environ.get("KOSVM_ALLOW_ANY_ADAPTER") != "1":
        ps = os.path.join(os.environ.get("SystemRoot", r"C:\Windows"), "System32", "WindowsPowerShell", "v1.0", "powershell.exe")
        out = subprocess.run([ps,"-NoProfile", "-Command", f"(Get-NetIPAddress -IPAddress '{ip}').InterfaceAlias"],
                             capture_output=True, text=True, timeout=30).stdout.strip()
        if "vmnet" not in out.lower():
            sys.exit(f"{text} belongs to the adapter '{out}', not to a VMware VMnet adapter (set KOSVM_ALLOW_ANY_ADAPTER=1 only if you know why)")
    return str(ip)


def load_token():
    f = STATE / "token.txt"
    if not f.exists():
        f.write_text(secrets.token_urlsafe(24))
    token = f.read_text().strip()
    if len(token) < 20:
        sys.exit("token.txt is too short: delete it and start again to get a new one")
    return token


check_state()
TOKEN = load_token()


def safe(name):
    name = os.path.basename(name)
    if not name or name.startswith("."):
        raise ValueError(name)
    return name


class H(http.server.BaseHTTPRequestHandler):
    timeout = 30  # a peer that connects and says nothing must not hold a thread for ever

    def log_message(self, *a):
        pass

    def send(self, code, body=b"", ctype="application/octet-stream"):
        self.send_response(code)
        self.send_header("Content-Type", ctype)
        self.send_header("Content-Length", str(len(body)))
        self.end_headers()
        self.wfile.write(body)

    def authorized(self):
        given = self.headers.get("X-Token", "")
        if hmac.compare_digest(given.encode(), TOKEN.encode()):
            return True
        # Without the token nothing is read (a peer on the segment must not make the host buffer up to 64 MB per connection).
        self.close_connection = True
        self.send(401)
        return False

    def script(self, name):
        base = f"http://{BIND}:{PORT}".encode()
        return (ROOT / name).read_bytes().replace(b"__TOKEN__", TOKEN.encode()).replace(b"__BASE__", base)

    def do_GET(self):
        if not self.authorized():
            return
        u = urllib.parse.urlparse(self.path)
        if u.path == "/a":
            return self.send(200, self.script("bootstrap.ps1"), "text/plain")
        if u.path == "/agent":
            return self.send(200, self.script("agent.ps1"), "text/plain")
        if u.path == "/next":
            jobs = sorted((STATE / "queue").glob("*.ps1"))
            if not jobs:
                return self.send(204)
            job = jobs[0]
            if not JOB_ID.fullmatch(job.stem):
                job.rename(job.with_suffix(".bad"))  # a name the guest must never turn into a path
                return self.send(204)
            body = job.stem.encode() + b"\n" + job.read_bytes()
            job.rename(job.with_suffix(".sent"))
            return self.send(200, body, "text/plain")
        if u.path.startswith("/f/"):
            try:
                p = STATE / "files" / safe(urllib.parse.unquote(u.path[3:]))
            except ValueError:
                return self.send(404)
            if p.is_file():
                return self.send(200, p.read_bytes())
        return self.send(404)

    def do_POST(self):
        if not self.authorized():
            return
        u = urllib.parse.urlparse(self.path)
        q = urllib.parse.parse_qs(u.query)
        try:
            size = int(self.headers.get("Content-Length", 0))
        except ValueError:
            return self.send(400)
        if size < 0 or size > MAX_UPLOAD:
            return self.send(413)
        data = self.rfile.read(size)
        try:
            if u.path == "/result":
                if not JOB_ID.fullmatch(q["id"][0]):
                    return self.send(400)
                part = STATE / "results" / (q["id"][0] + ".part")
                part.write_bytes(data)
                os.replace(part, STATE / "results" / (q["id"][0] + ".txt"))  # vm.sh never sees half a result
                return self.send(200)
            if u.path == "/up":
                (STATE / "uploads" / safe(q["name"][0])).write_bytes(data)
                return self.send(200)
        except (ValueError, KeyError):
            return self.send(400)
        if u.path == "/hb":
            (STATE / "heartbeat.txt").write_bytes(data)
            return self.send(200)
        return self.send(404)


if __name__ == "__main__":
    addr = check_bind(BIND)
    BIND = addr
    print(f"listening on {addr}:{PORT}; state in {STATE} (token in token.txt there)")
    print("guest bootstrap (run in an administrator PowerShell inside a TEST VM):")
    print(f"  iex (iwr http://{addr}:{PORT}/a -Headers @{{'X-Token'='<token>'}} -useb).content")
    http.server.ThreadingHTTPServer((addr, PORT), H).serve_forever()
