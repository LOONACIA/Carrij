"""원격 서버의 페어링과 기기 토큰 (설계 §6.7).

상태 폴더의 파일로만 주고받는다. `pair` 명령(서버 컴퓨터의 터미널)이 코드를 쓰고, 실행 중인 서버가
`POST /v1/pair`로 받은 코드를 확인해 기기 토큰을 발급한다. 상태 폴더에 쓸 수 있는 사람만 페어링을 열 수 있다.

- server.json   {"id": 서버 ID}
- devices.json  {"devices": [{id, name, token_hash, paired_at, last_seen}]}  토큰은 SHA-256 해시만
- pairing.json  {code_hash, expires, attempts} → 쓰이면 {used_by, used_at}
"""

from __future__ import annotations

import hashlib
import hmac
import json
import os
import secrets
import sys
import threading
import logging
import time
from dataclasses import dataclass
from pathlib import Path

CODE_DIGITS = 6
CODE_TTL_S = 5 * 60
MAX_ATTEMPTS = 5
LAST_SEEN_INTERVAL_S = 60 * 60  # last_seen은 이 간격보다 자주 파일에 쓰지 않는다
MAX_DEVICE_NAME = 64

log = logging.getLogger("voxt.pairing")


def default_state_dir() -> Path:
    if sys.platform == "win32":
        base = os.environ.get("LOCALAPPDATA") or str(Path.home() / "AppData" / "Local")
        return Path(base) / "voxt" / "server"
    return Path.home() / ".config" / "voxt"


def _hash(value: str) -> str:
    return hashlib.sha256(value.encode()).hexdigest()


class StateFileError(Exception):
    """상태 파일이 있는데 읽을 수 없다. 덮어쓰면 기기 목록·서버 ID를 잃으므로 쓰지 않고 멈춘다."""


def _read_json(path: Path, broken_ok: bool = False) -> dict | None:
    """없으면 None. 깨졌으면 StateFileError (`broken_ok`면 None: 잃어도 되는 pairing.json용)."""
    try:
        data = json.loads(path.read_text(encoding="utf-8"))
    except FileNotFoundError:
        return None
    except (OSError, ValueError) as e:
        if broken_ok:
            return None
        raise StateFileError(f"{path}을(를) 읽을 수 없습니다 ({e}). 고치거나 지운 뒤 다시 시도하세요.") from e
    if not isinstance(data, dict):
        if broken_ok:
            return None
        raise StateFileError(f"{path}의 형식이 잘못됐습니다. 고치거나 지운 뒤 다시 시도하세요.")
    return data


def _write_json(path: Path, data: dict) -> None:
    """임시 파일에 쓰고 바꿔치기해서, 읽는 쪽이 반쯤 쓴 파일을 보지 않게 한다. 권한 600."""
    path.parent.mkdir(parents=True, exist_ok=True)
    tmp = path.with_name(f".{path.name}.{os.getpid()}.tmp")
    fd = os.open(tmp, os.O_WRONLY | os.O_CREAT | os.O_TRUNC, 0o600)
    with os.fdopen(fd, "w", encoding="utf-8") as f:
        json.dump(data, f, ensure_ascii=False, indent=2)
    os.replace(tmp, path)


class PairingError(Exception):
    def __init__(self, status: int, type_: str, message: str):
        super().__init__(message)
        self.status = status
        self.type = type_


@dataclass(frozen=True)
class Device:
    id: str
    name: str
    paired_at: float
    last_seen: float | None


class StateDir:
    def __init__(self, path: Path, clock=time.time):
        self.path = Path(path)
        self.clock = clock
        self._lock = threading.Lock()
        self._devices_mtime: int | None = None
        self._hashes: dict[str, str] = {}  # token_hash → device id
        self._seen_written: dict[str, float] = {}

    @property
    def server_file(self) -> Path:
        return self.path / "server.json"

    @property
    def devices_file(self) -> Path:
        return self.path / "devices.json"

    @property
    def pairing_file(self) -> Path:
        return self.path / "pairing.json"

    # ---- 서버 ID ----

    def server_id(self) -> str:
        data = _read_json(self.server_file) or {}
        sid = data.get("id")
        if not isinstance(sid, str) or not sid:
            sid = secrets.token_hex(8)
            _write_json(self.server_file, {**data, "id": sid})
        return sid

    # ---- 기기 ----

    def _load_devices(self) -> list[dict]:
        data = _read_json(self.devices_file) or {}
        devices = data.get("devices")
        return [d for d in devices if isinstance(d, dict)] if isinstance(devices, list) else []

    def devices(self) -> list[Device]:
        return [Device(d.get("id", ""), d.get("name", ""), d.get("paired_at", 0), d.get("last_seen"))
                for d in self._load_devices()]

    def _refresh(self) -> None:
        """devices.json이 바뀌었으면 다시 읽는다 (`pair --remove`가 재시작 없이 반영되게)."""
        try:
            mtime = self.devices_file.stat().st_mtime_ns
        except FileNotFoundError:
            mtime = None
        if mtime == self._devices_mtime:
            return
        self._devices_mtime = mtime
        try:
            devices = self._load_devices()
        except StateFileError as e:
            log.error("기기 토큰을 받지 않습니다: %s", e)  # 고쳐서 파일이 바뀌면 다시 읽는다
            devices = []
        self._hashes = {d["token_hash"]: d.get("id", "") for d in devices if isinstance(d.get("token_hash"), str)}

    def verify(self, token: str) -> str | None:
        """기기 토큰이면 기기 ID를 돌려준다."""
        if not token:
            return None
        digest = _hash(token)
        with self._lock:
            self._refresh()
            device_id = None
            for known, did in self._hashes.items():
                if hmac.compare_digest(known, digest):
                    device_id = did
            if device_id is not None:
                self._touch(device_id)
            return device_id

    def _touch(self, device_id: str) -> None:
        now = self.clock()
        if now - self._seen_written.get(device_id, 0) < LAST_SEEN_INTERVAL_S:
            return
        self._seen_written[device_id] = now
        try:
            devices = self._load_devices()
            for d in devices:
                if d.get("id") == device_id:
                    d["last_seen"] = now
            _write_json(self.devices_file, {"devices": devices})
        except (OSError, StateFileError):
            pass  # last_seen은 참고용이라 실패해도 인증에는 영향 없음

    def add_device(self, name: str, replace_id: str | None = None) -> tuple[str, Device]:
        """새 토큰을 만든다. `replace_id`가 목록에 있으면 그 항목을 같은 ID로 바꾸고(이전 토큰은 끊김), 없으면 더한다."""
        token = secrets.token_urlsafe(32)
        now = self.clock()
        devices = self._load_devices()
        old = next((d for d in devices if replace_id and d.get("id") == replace_id), None)
        device = {"id": old["id"] if old else secrets.token_hex(6), "name": name, "token_hash": _hash(token),
                  "paired_at": now, "last_seen": now}
        devices = [device if d is old else d for d in devices] if old else devices + [device]
        _write_json(self.devices_file, {"devices": devices})
        self._devices_mtime = None  # 같은 시각 단위 안에 다시 써도 이전 토큰이 남지 않게 다음 확인에서 다시 읽는다
        self._seen_written[device["id"]] = now
        return token, Device(device["id"], name, now, now)

    def remove_device(self, name_or_id: str) -> list[Device]:
        devices = self._load_devices()
        keep = [d for d in devices if name_or_id not in (d.get("name"), d.get("id"))]
        removed = [Device(d.get("id", ""), d.get("name", ""), d.get("paired_at", 0), d.get("last_seen"))
                   for d in devices if d not in keep]
        if removed:
            _write_json(self.devices_file, {"devices": keep})
        return removed

    # ---- 페어링 코드 ----

    def open_pairing(self) -> str:
        code = "".join(secrets.choice("0123456789") for _ in range(CODE_DIGITS))
        _write_json(self.pairing_file, {"code_hash": _hash(code), "expires": self.clock() + CODE_TTL_S, "attempts": 0})
        return code

    def pairing_state(self) -> dict | None:
        return _read_json(self.pairing_file, broken_ok=True)

    def close_pairing(self) -> None:
        try:
            self.pairing_file.unlink()
        except FileNotFoundError:
            pass

    def pair(self, code: str, device_name: str, previous_id: str | None = None) -> tuple[str, Device]:
        """코드가 맞으면 기기 토큰을 준다. `previous_id`: 이 기기가 전에 받은 기기 ID (다시 페어링하면 그 항목을 바꾼다)."""
        name = " ".join(str(device_name or "").split())[:MAX_DEVICE_NAME] or "이름 없는 기기"
        code = "".join(str(code or "").split())
        with self._lock:
            state = _read_json(self.pairing_file, broken_ok=True)
            if not state or "code_hash" not in state:
                raise PairingError(403, "pairing_closed",
                                   "페어링이 열려 있지 않습니다. 서버 컴퓨터에서 pair 명령으로 코드를 받으세요.")
            if self.clock() > state.get("expires", 0):
                self.close_pairing()
                raise PairingError(403, "pairing_expired", "코드가 만료됐습니다. pair 명령을 다시 실행하세요.")
            if not hmac.compare_digest(_hash(code), state["code_hash"]):
                attempts = int(state.get("attempts", 0)) + 1
                if attempts >= MAX_ATTEMPTS:
                    self.close_pairing()
                    raise PairingError(403, "pairing_locked",
                                       "코드가 여러 번 틀려 폐기했습니다. pair 명령을 다시 실행하세요.")
                _write_json(self.pairing_file, {**state, "attempts": attempts})
                raise PairingError(403, "pairing_wrong_code", f"코드가 틀렸습니다 ({MAX_ATTEMPTS - attempts}번 남음).")
            try:
                token, device = self.add_device(name, replace_id=str(previous_id or "").strip() or None)
            except StateFileError as e:
                log.error("페어링 실패: %s", e)
                raise PairingError(500, "state_broken", "서버의 기기 목록 파일이 깨져 있습니다. 서버 로그를 확인하세요.") from e
            _write_json(self.pairing_file, {"used_by": device.name, "used_at": self.clock()})
            return token, device
