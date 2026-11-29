# Tests of the VM channel server's rules (no VM needed). Run: python -I scripts/vm/test_server.py -v
import http.client
import os
import pathlib
import subprocess
import sys
import tempfile
import threading
import unittest

HERE = pathlib.Path(__file__).resolve().parent
_state = tempfile.TemporaryDirectory()
os.environ["KOSVM_STATE"] = _state.name
sys.path.insert(0, str(HERE))
import server  # noqa: E402  (reads KOSVM_STATE at import)


class ServerRules(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        # The handler is exercised on loopback with an ephemeral port: check_bind (below) is what keeps the real server off it.
        cls.httpd = server.http.server.ThreadingHTTPServer(("127.0.0.1", 0), server.H)
        cls.port = cls.httpd.server_address[1]
        server.BIND, server.PORT = "192.168.235.1", 8765
        threading.Thread(target=cls.httpd.serve_forever, daemon=True).start()

    @classmethod
    def tearDownClass(cls):
        cls.httpd.shutdown()

    def call(self, method, path, token=True, body=b""):
        c = http.client.HTTPConnection("127.0.0.1", self.port, timeout=5)
        headers = {"X-Token": server.TOKEN} if token else {}
        c.request(method, path, body=body, headers=headers)
        r = c.getresponse()
        data = r.read()
        c.close()
        return r.status, data

    def test_every_request_needs_the_token(self):
        for method, path in (("GET", "/next"), ("GET", "/a"), ("GET", "/agent"), ("GET", "/f/x"), ("POST", "/result?id=1"), ("POST", "/up?name=x"), ("POST", "/hb")):
            self.assertEqual(self.call(method, path, token=False, body=b"x" if method == "POST" else b"")[0], 401, path)
        self.assertFalse((server.STATE / "results" / "1.txt").exists())

    def test_wrong_token_is_refused(self):
        c = http.client.HTTPConnection("127.0.0.1", self.port, timeout=5)
        c.request("GET", "/next", headers={"X-Token": server.TOKEN[:-1] + ("y" if server.TOKEN.endswith("x") else "x")})
        self.assertEqual(c.getresponse().status, 401)

    def test_bootstrap_has_token_and_address_filled_in(self):
        status, body = self.call("GET", "/a")
        self.assertEqual(status, 200)
        self.assertIn(server.TOKEN.encode(), body)
        self.assertIn(b"http://192.168.235.1:8765", body)
        self.assertNotIn(b"__TOKEN__", body)
        self.assertNotIn(b"__BASE__", body)

    def test_a_queued_job_is_handed_out_once(self):
        (server.STATE / "queue" / "job1.ps1").write_bytes(b"whoami")
        status, body = self.call("GET", "/next")
        self.assertEqual((status, body), (200, b"job1\nwhoami"))
        self.assertEqual(self.call("GET", "/next")[0], 204)

    def test_a_job_name_that_is_not_a_plain_id_is_never_handed_out(self):
        (server.STATE / "queue" / "bad name.ps1").write_bytes(b"whoami")
        self.assertEqual(self.call("GET", "/next")[0], 204)
        self.assertTrue((server.STATE / "queue" / "bad name.bad").exists())

    def test_result_ids_cannot_leave_the_results_folder(self):
        self.assertEqual(self.call("POST", "/result?id=..%2f..%2fpwn", body=b"x")[0], 400)
        self.assertEqual(self.call("POST", "/result?id=job1", body=b"out")[0], 200)
        self.assertEqual((server.STATE / "results" / "job1.txt").read_bytes(), b"out")

    def test_a_result_id_with_a_trailing_newline_is_refused(self):
        self.assertEqual(self.call("POST", "/result?id=x%0A", body=b"x")[0], 400)
        self.assertEqual(list((server.STATE / "results").glob("x*")), [])

    def test_files_are_only_served_from_the_files_folder(self):
        (server.STATE / "files").mkdir(exist_ok=True)
        (server.STATE / "files" / "a.ps1").write_bytes(b"ok")
        self.assertEqual(self.call("GET", "/f/a.ps1"), (200, b"ok"))
        for p in ("/f/..%2ftoken.txt", "/f/..%5ctoken.txt", "/f/.hidden"):
            self.assertEqual(self.call("GET", p)[0], 404, p)


class StartupRules(unittest.TestCase):
    def test_only_a_private_non_loopback_ipv4_may_be_bound(self):
        for bad in ("0.0.0.0", "127.0.0.1", "8.8.8.8", "::", "::1"):
            with self.assertRaises(SystemExit, msg=bad):
                server.check_bind(bad)

    def test_loopback_is_refused_by_its_own_rule_not_only_by_the_adapter_check(self):
        # With the VMnet adapter check switched off, the address rules alone must still refuse loopback and unspecified addresses.
        old = os.environ.get("KOSVM_ALLOW_ANY_ADAPTER")
        os.environ["KOSVM_ALLOW_ANY_ADAPTER"] = "1"
        try:
            for bad in ("127.0.0.1", "0.0.0.0", "8.8.8.8"):
                with self.assertRaises(SystemExit, msg=bad):
                    server.check_bind(bad)
        finally:
            if old is None:
                del os.environ["KOSVM_ALLOW_ANY_ADAPTER"]
            else:
                os.environ["KOSVM_ALLOW_ANY_ADAPTER"] = old

    def test_the_state_folder_cannot_be_inside_the_repository(self):
        inside = HERE.parent.parent / "queue-test-should-never-exist"
        env = dict(os.environ, KOSVM_STATE=str(inside))
        r = subprocess.run([sys.executable, "-I", str(HERE / "server.py")], env=env, capture_output=True, text=True, timeout=30)
        self.assertNotEqual(r.returncode, 0)
        self.assertIn("inside the repository", r.stderr)
        self.assertFalse(inside.exists())


class DumpRules(unittest.TestCase):
    """wfp-dump.ps1 is the only way host-side WFP dumps are made, and it never writes inside the repository."""

    SCRIPT = HERE / "wfp-dump.ps1"

    def run_script(self, state):
        env = dict(os.environ, KOSVM_STATE=str(state))
        return subprocess.run(["powershell.exe", "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", str(self.SCRIPT), "-PathOnly"],
                              env=env, capture_output=True, text=True, timeout=60)

    def test_the_dumps_folder_is_under_the_state_folder_outside_the_repository(self):
        with tempfile.TemporaryDirectory() as outside:
            r = self.run_script(outside)
            self.assertEqual(r.returncode, 0, r.stderr)
            # Compared by folder name: the runner's temp path has an 8.3 short form (RUNNER~1) that Python and PowerShell spell differently.
            dumps = pathlib.Path(r.stdout.strip())
            self.assertEqual(dumps.name, "dumps")
            self.assertEqual(dumps.parent.name, pathlib.Path(outside).name)
    def test_a_state_folder_inside_the_repository_is_refused_and_nothing_is_created(self):
        inside = HERE.parent.parent / "dump-test-should-never-exist"
        r = self.run_script(inside)
        self.assertEqual(r.returncode, 2, r.stderr)
        self.assertIn("inside the repository", r.stderr)
        self.assertFalse(inside.exists())

    def test_a_state_folder_that_is_a_link_is_refused(self):
        with tempfile.TemporaryDirectory() as base:
            target = pathlib.Path(base) / "target"
            target.mkdir()
            link = pathlib.Path(base) / "link"
            made = subprocess.run(["cmd", "/c", "mklink", "/J", str(link), str(target)], capture_output=True, text=True)
            self.assertEqual(made.returncode, 0, made.stdout + made.stderr)
            r = self.run_script(link)
            self.assertEqual(r.returncode, 3, r.stderr)
            self.assertIn("is a link", r.stderr)
            self.assertEqual(list(target.iterdir()), [])  # nothing was created through the junction

    def test_no_script_or_agent_asks_netsh_for_a_bare_file_name(self):
        # `netsh wfp show filters` (no file=<full path>) drops filters.xml in the current folder: only wfp-dump.ps1 may call it, with a full path.
        for p in HERE.rglob("*"):
            if p.is_file() and p.suffix in {".ps1", ".sh", ".py", ".cs", ".md"} and p.name not in {"wfp-dump.ps1", "test_server.py", "README.md"}:
                text = p.read_text(encoding="utf-8", errors="replace").lower()
                self.assertNotIn("wfp show", text, str(p))


if __name__ == "__main__":
    unittest.main()
