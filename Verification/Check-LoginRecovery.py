import argparse
import ctypes
import json
import secrets
import select
import socket
import struct
import subprocess
import sys
import time
from contextlib import ExitStack, closing
from ctypes import wintypes
from pathlib import Path


user32 = ctypes.WinDLL("user32", use_last_error=True)
WindowCallback = ctypes.WINFUNCTYPE(wintypes.BOOL, wintypes.HWND, wintypes.LPARAM)
user32.EnumWindows.argtypes = [WindowCallback, wintypes.LPARAM]
user32.EnumChildWindows.argtypes = [wintypes.HWND, WindowCallback, wintypes.LPARAM]
user32.GetWindowThreadProcessId.argtypes = [wintypes.HWND, ctypes.POINTER(wintypes.DWORD)]
user32.GetClassNameW.argtypes = [wintypes.HWND, wintypes.LPWSTR, ctypes.c_int]
user32.GetWindowRect.argtypes = [wintypes.HWND, ctypes.POINTER(wintypes.RECT)]
user32.GetClientRect.argtypes = [wintypes.HWND, ctypes.POINTER(wintypes.RECT)]
user32.SendMessageW.argtypes = [wintypes.HWND, wintypes.UINT, wintypes.WPARAM, wintypes.LPARAM]
user32.SendMessageW.restype = wintypes.LPARAM
user32.PostMessageW.argtypes = [wintypes.HWND, wintypes.UINT, wintypes.WPARAM, wintypes.LPARAM]


def list_windows(parent=None):
    result = []

    @WindowCallback
    def collect(hwnd, _):
        result.append(hwnd)
        return True

    if parent:
        user32.EnumChildWindows(parent, collect, 0)
    else:
        user32.EnumWindows(collect, 0)
    return result


def login_window(process):
    until = time.monotonic() + 10
    while time.monotonic() < until and process.poll() is None:
        for hwnd in list_windows():
            pid = wintypes.DWORD()
            user32.GetWindowThreadProcessId(hwnd, ctypes.byref(pid))
            if pid.value != process.pid:
                continue
            fields = []
            for child in list_windows(hwnd):
                name = ctypes.create_unicode_buffer(256)
                user32.GetClassNameW(child, name, len(name))
                if ".EDIT." in name.value.upper():
                    bounds = wintypes.RECT()
                    user32.GetWindowRect(child, ctypes.byref(bounds))
                    fields.append((bounds.top, child))
            if len(fields) == 3:
                first, second, host = sorted(fields)
                address = ctypes.create_unicode_buffer(64)
                user32.SendMessageW(host[1], 0x000D, len(address), ctypes.addressof(address))
                if second[0] - first[0] > 20 and host[0] - second[0] > 20 and address.value == "127.0.0.1":
                    return hwnd, [first[1], second[1], host[1]]
        time.sleep(0.04)
    raise RuntimeError("The client's three login fields did not appear")


def set_field(field, value):
    data = ctypes.create_unicode_buffer(value)
    user32.SendMessageW(field, 0x000C, 0, ctypes.addressof(data))


def click(form, y):
    bounds = wintypes.RECT()
    if not user32.GetClientRect(form, ctypes.byref(bounds)):
        raise ctypes.WinError(ctypes.get_last_error())
    scale = min(bounds.right / 1120, bounds.bottom / 680)
    px = round((bounds.right - 1120 * scale) / 2 + 850 * scale)
    py = round((bounds.bottom - 680 * scale) / 2 + y * scale)
    position = px | (py << 16)
    user32.SendMessageW(form, 0x0201, 1, position)
    user32.SendMessageW(form, 0x0202, 0, position)


def click_until_ready(form, stream, seconds, message):
    end = time.monotonic() + seconds
    while time.monotonic() < end:
        click(form, 466)
        if select.select([stream], [], [], 0.16)[0]:
            return
    raise TimeoutError(message)


def listener():
    stream = socket.socket()
    stream.bind(("127.0.0.1", 0))
    stream.listen()
    stream.settimeout(8)
    return stream


def read_exact(stream, count):
    data = bytearray()
    while len(data) < count:
        part = stream.recv(count - len(data))
        if not part:
            raise EOFError("Unexpected end of test connection")
        data.extend(part)
    return data


def receive(stream, kind):
    stream.settimeout(5)
    try:
        length, = struct.unpack("<I", read_exact(stream, 4))
    except EOFError as error:
        raise EOFError(f"Connection closed before {kind}") from error
    if not 0 < length <= 65535:
        raise ValueError("Unexpected test frame length")
    packet = json.loads(read_exact(stream, length))
    if packet["Type"] != kind:
        raise AssertionError(f"Expected {kind}, got {packet['Type']}")
    return packet


def send(stream, kind, **values):
    body = json.dumps(dict(Type=kind, **values)).encode("utf-8")
    stream.sendall(struct.pack("<I", len(body)) + body)


def check(player, scenario):
    with ExitStack() as stack:
        login = stack.enter_context(closing(listener()))
        game = stack.enter_context(closing(listener()))
        options = subprocess.STARTUPINFO()
        options.dwFlags |= subprocess.STARTF_USESHOWWINDOW
        options.wShowWindow = 4
        args = [str(player), "--login-port", str(login.getsockname()[1])]
        process = subprocess.Popen(args, cwd=player.parent, startupinfo=options)
        form = None
        try:
            active = stack.enter_context(closing(login.accept()[0]))
            form, fields = login_window(process)
            username = "recover_" + secrets.token_hex(4)
            password = secrets.token_hex(12)
            set_field(fields[0], username)
            set_field(fields[1], password)
            if scenario == "after-registration":
                click(form, 523)
                time.sleep(0.12)
            click_until_ready(form, active, 4, "The first login button never issued a request")
            if scenario == "after-registration":
                receive(active, "C2S_ResisterReq")
                send(active, "S2C_ResisterRes", Result=True, Code="OK")
            first = receive(active, "C2S_LoginReq")
            if (first["ID"], first["Password"]) != (username, password):
                raise AssertionError("Unexpected login field values")
            if scenario == "game-close":
                send(active, "S2C_LoginRes", Result=True, Ticket="local-ui-check", GamePort=game.getsockname()[1])
                active.close()
                active = stack.enter_context(closing(game.accept()[0]))
                if receive(active, "C2S_EnterGameReq")["Ticket"] != "local-ui-check":
                    raise AssertionError("Unexpected game handoff")
            if scenario != "silent-login":
                active.close()
            started = time.monotonic()
            limit = 12 if scenario == "silent-login" else 4
            click_until_ready(form, login, limit, "The same window did not open a new login connection")
            retry = stack.enter_context(closing(login.accept()[0]))
            second = receive(retry, "C2S_LoginReq")
            elapsed = round((time.monotonic() - started) * 1000)
            if (second["ID"], second["Password"]) != (username, password):
                raise AssertionError("Login fields were lost on retry")
            send(retry, "S2C_LoginRes", Result=False, Code="BadLogin")
            click_until_ready(form, retry, 3, "An ordinary rejected login did not re-enable the button")
            receive(retry, "C2S_LoginReq")
            return dict(scenario=scenario, outcome="pass", retryMs=elapsed,
                        sameProcess=True, credentialsRetained=True, rejectedLoginRetry=True)
        finally:
            if form:
                user32.PostMessageW(form, 0x0010, 0, 0)
            try:
                process.wait(timeout=3)
            except subprocess.TimeoutExpired:
                process.terminate()
                process.wait(timeout=4)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--client", type=Path, default=Path(__file__).resolve().parents[1] / "Release/Client/FishArena.exe")
    scenarios = ("login-close", "game-close", "after-registration", "silent-login")
    ap.add_argument("--scenario", choices=scenarios)
    ap.add_argument("--output", type=Path)
    args = ap.parse_args()
    player = args.client.resolve(strict=True)
    try:
        user32.SetProcessDPIAware()
    except AttributeError:
        pass
    results = []
    for scenario in ([args.scenario] if args.scenario else scenarios):
        try:
            row = check(player, scenario)
        except (OSError, ValueError, EOFError, AssertionError, RuntimeError) as error:
            row = dict(scenario=scenario, outcome="fail", error=str(error))
        results.append(row)
        print(json.dumps(row), flush=True)
    if args.output:
        args.output.write_text(json.dumps(results, indent=2) + "\n", encoding="utf-8")
    return int(any(row["outcome"] != "pass" for row in results))


if __name__ == "__main__":
    sys.exit(main())
