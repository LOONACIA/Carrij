import json
import os
from pathlib import Path

import pytest
from fastapi.testclient import TestClient

from test_app import FakeEngine, post, wav_bytes
from voxt_server import pairing
from voxt_server.app import create_app
from voxt_server.pairing import MAX_ATTEMPTS, StateDir, StateFileError, default_state_dir

ADMIN = "admin-token"


class Clock:
    def __init__(self):
        self.now = 1_000_000.0

    def __call__(self):
        return self.now


@pytest.fixture
def clock():
    return Clock()


@pytest.fixture
def state(tmp_path, clock):
    return StateDir(tmp_path, clock=clock)


def remote_client(state, token=ADMIN):
    return TestClient(create_app(FakeEngine(), token=token, state=state, server_name="맥미니"))


def bearer(token):
    return {"Authorization": f"Bearer {token}"}


def pair(c, code, name="데스크톱"):
    return c.post("/v1/pair", json={"code": code, "device_name": name})


def test_pair_issues_device_token(state):
    c = remote_client(state)
    code = state.open_pairing()
    r = pair(c, code)
    assert r.status_code == 200, r.text
    body = r.json()
    assert body["server_name"] == "맥미니"
    assert body["server_id"] == state.server_id()
    token = body["token"]
    assert c.get("/health", headers=bearer(token)).status_code == 200
    assert post(c, wav_bytes(1.0), headers=bearer(token)).status_code == 200
    # 서버는 토큰 원문을 저장하지 않는다
    assert token not in state.devices_file.read_text(encoding="utf-8")
    assert [d.name for d in state.devices()] == ["데스크톱"]
    # pair 명령이 기다리는 표시
    assert state.pairing_state()["used_by"] == "데스크톱"


def test_repair_replaces_previous_entry(state):
    """같은 기기가 다시 페어링하면(previous_device_id) 항목이 쌓이지 않고, 이전 토큰은 끊긴다."""
    c = remote_client(state)
    first = pair(c, state.open_pairing()).json()
    other = pair(c, state.open_pairing(), name="노트북").json()
    r = c.post("/v1/pair", json={"code": state.open_pairing(), "device_name": "데스크톱-새이름",
                                 "previous_device_id": first["device_id"]})
    assert r.status_code == 200, r.text
    again = r.json()
    assert again["device_id"] == first["device_id"]
    assert sorted(d.name for d in state.devices()) == ["노트북", "데스크톱-새이름"]
    assert c.get("/health", headers=bearer(first["token"])).status_code == 401
    assert c.get("/health", headers=bearer(again["token"])).status_code == 200
    assert c.get("/health", headers=bearer(other["token"])).status_code == 200
    # 목록에 없는 ID면 새로 더한다
    r = c.post("/v1/pair", json={"code": state.open_pairing(), "device_name": "태블릿", "previous_device_id": "없는-ID"})
    assert r.json()["device_id"] != "없는-ID"
    assert len(state.devices()) == 3


def test_code_is_single_use(state):
    c = remote_client(state)
    code = state.open_pairing()
    assert pair(c, code).status_code == 200
    r = pair(c, code)
    assert r.status_code == 403
    assert r.json()["error"]["type"] == "pairing_closed"


def test_pair_without_open_code(state):
    r = pair(remote_client(state), "123456")
    assert r.status_code == 403
    assert r.json()["error"]["type"] == "pairing_closed"


def test_code_expires(state, clock):
    c = remote_client(state)
    code = state.open_pairing()
    clock.now += 5 * 60 + 1
    r = pair(c, code)
    assert r.status_code == 403
    assert r.json()["error"]["type"] == "pairing_expired"
    assert state.pairing_state() is None


def test_code_locked_after_wrong_attempts(state):
    c = remote_client(state)
    code = state.open_pairing()
    wrong = "000000" if code != "000000" else "111111"
    for i in range(MAX_ATTEMPTS - 1):
        r = pair(c, wrong)
        assert r.json()["error"]["type"] == "pairing_wrong_code"
    assert pair(c, wrong).json()["error"]["type"] == "pairing_locked"
    # 맞는 코드도 이제는 안 된다
    assert pair(c, code).json()["error"]["type"] == "pairing_closed"


def test_code_accepts_spaces(state):
    code = state.open_pairing()
    assert pair(remote_client(state), f"{code[:3]} {code[3:]}").status_code == 200


def test_remove_takes_effect_without_restart(state):
    c = remote_client(state)
    token = pair(c, state.open_pairing(), name="노트북").json()["token"]
    assert c.get("/health", headers=bearer(token)).status_code == 200
    # pair --remove는 다른 프로세스에서 파일만 바꾼다
    other = StateDir(state.path)
    assert [d.name for d in other.remove_device("노트북")] == ["노트북"]
    # 같은 초 안에 바뀌어도 알아채도록 mtime을 확실히 다르게
    st = state.devices_file.stat()
    os.utime(state.devices_file, ns=(st.st_atime_ns, st.st_mtime_ns + 1_000_000))
    assert c.get("/health", headers=bearer(token)).status_code == 401


def test_admin_token_still_works(state):
    c = remote_client(state)
    assert c.get("/health", headers=bearer(ADMIN)).status_code == 200
    assert c.get("/health", headers=bearer("wrong")).status_code == 401
    assert c.get("/health").status_code == 401


def test_remote_without_admin_token(state):
    c = remote_client(state, token=None)
    assert c.get("/health").status_code == 401
    assert c.get("/health", headers=bearer("")).status_code == 401
    token = pair(c, state.open_pairing()).json()["token"]
    assert c.get("/health", headers=bearer(token)).status_code == 200


def test_health_reports_server_identity(state):
    body = remote_client(state).get("/health", headers=bearer(ADMIN)).json()
    assert body["server_id"] == state.server_id()
    assert body["server_name"] == "맥미니"


def test_server_id_is_stable(tmp_path):
    first = StateDir(tmp_path).server_id()
    assert StateDir(tmp_path).server_id() == first
    assert json.loads((tmp_path / "server.json").read_text())["id"] == first


def test_pair_endpoint_only_in_remote_mode():
    c = TestClient(create_app(FakeEngine(), token=ADMIN))
    assert c.post("/v1/pair", json={"code": "123456"}).status_code == 401


def test_pair_body_is_small(state):
    state.open_pairing()
    r = remote_client(state).post("/v1/pair", content=b"x" * 5000, headers={"Content-Type": "application/json"})
    assert r.status_code == 413


def test_broken_state_files_are_never_overwritten(state):
    """깨진 devices.json·server.json을 덮어쓰면 다른 기기의 연결·서버 ID를 모두 잃는다: 쓰지 않고 멈춘다."""
    c = remote_client(state)
    token = pair(c, state.open_pairing()).json()["token"]
    broken = '{"devices": [ 깨진'
    state.devices_file.write_text(broken, encoding="utf-8")

    r = pair(c, state.open_pairing(), name="노트북")
    assert r.status_code == 500
    assert r.json()["error"]["type"] == "state_broken"
    with pytest.raises(StateFileError):
        state.remove_device("데스크톱")
    assert c.get("/health", headers=bearer(token)).status_code == 401  # 목록을 못 읽으면 기기 토큰은 거부
    assert state.devices_file.read_text(encoding="utf-8") == broken

    state.server_file.write_text("[]", encoding="utf-8")
    with pytest.raises(StateFileError):
        state.server_id()
    assert state.server_file.read_text(encoding="utf-8") == "[]"


def test_default_state_dir_per_os(monkeypatch):
    monkeypatch.setattr(Path, "home", lambda: Path("/home/u"))
    monkeypatch.setattr(pairing.sys, "platform", "darwin")
    assert default_state_dir() == Path("/home/u/.config/voxt")
    monkeypatch.setattr(pairing.sys, "platform", "win32")
    monkeypatch.setenv("LOCALAPPDATA", "/appdata")
    assert default_state_dir() == Path("/appdata/voxt/server")
    monkeypatch.delenv("LOCALAPPDATA")
    assert default_state_dir() == Path("/home/u/AppData/Local/voxt/server")
