"""원격 서버를 같은 LAN에 mDNS(`_voxt._tcp.local`)로 알린다 (설계 §6.7).

- macOS: 시스템의 mDNSResponder에 `dns-sd -R`로 등록한다. Python 소켓(zeroconf)으로 직접 하면 다른 기기가 보낸
  질의를 받지 못하는 경우가 있었다(2026-12-16 확인: 자기 패킷만 받음). mDNSResponder는 주소가 바뀌어도 알아서 다시 알린다
- 그 밖(Windows·Linux 서버): Python zeroconf. 호스트 이름은 `voxt-<서버 ID>.local`로 따로 둔다
"""

from __future__ import annotations

import ipaddress
import logging
import shutil
import socket
import subprocess
import sys
import threading

log = logging.getLogger("voxt.advertise")

SERVICE_TYPE = "_voxt._tcp.local."


def default_server_name() -> str:
    name = socket.gethostname().split(".")[0]
    return name or "voxt"


PRIVATE_LAN = [ipaddress.IPv4Network(n) for n in ("10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16")]


def pick_addresses(candidates: list[str]) -> list[str]:
    """사설 LAN 주소가 있으면 그것만 알린다. VPN 주소(100.64/10 등)는 LAN의 PC에서 닿지 않는다."""
    usable = []
    for ip in candidates:
        addr = ipaddress.IPv4Address(ip)
        if not (addr.is_loopback or addr.is_link_local) and ip not in usable:
            usable.append(ip)
    lan = [ip for ip in usable if any(ipaddress.IPv4Address(ip) in n for n in PRIVATE_LAN)]
    return lan or usable


def lan_ipv4_addresses(bind_host: str) -> list[str]:
    """알릴 IPv4 주소. 특정 주소에 바인딩했으면 그 주소만, 0.0.0.0이면 이 컴퓨터의 주소 중에서 고른다."""
    if bind_host not in ("0.0.0.0", ""):
        return [bind_host]
    import ifaddr  # zeroconf가 함께 설치한다

    return pick_addresses([ip.ip for adapter in ifaddr.get_adapters() for ip in adapter.ips if isinstance(ip.ip, str)])


class Advertiser:
    """광고를 시작하고, 이 컴퓨터의 주소가 바뀌면(DHCP 갱신 등) 새 주소로 다시 알린다."""

    CHECK_INTERVAL_S = 30

    def __init__(self, name: str, server_id: str, port: int, bind_host: str, properties: dict[str, str]):
        self.name = name.replace(".", "-")  # 인스턴스 이름의 '.'은 DNS 레이블 구분자로 읽힌다
        self.server_id = server_id
        self.port = port
        self.bind_host = bind_host
        self.properties = {"id": server_id, **properties}
        self._zc = None
        self._info = None
        self._addresses: list[str] = []
        self._stop = threading.Event()
        self._thread: threading.Thread | None = None

    def _make_info(self, addresses: list[str], name: str):
        from zeroconf import ServiceInfo

        return ServiceInfo(SERVICE_TYPE, name, port=self.port, properties=self.properties,
                           server=f"voxt-{self.server_id}.local.", parsed_addresses=addresses)

    def start(self) -> None:
        from zeroconf import IPVersion, Zeroconf

        self._zc = Zeroconf(ip_version=IPVersion.V4Only)
        self._publish(lan_ipv4_addresses(self.bind_host))
        self._thread = threading.Thread(target=self._watch, name="mdns-watch", daemon=True)
        self._thread.start()

    def _publish(self, addresses: list[str]) -> None:
        if addresses == self._addresses:
            return
        if not addresses:
            log.warning("알릴 LAN 주소가 없어 mDNS 광고를 멈춥니다")
            if self._info is not None:
                self._zc.unregister_service(self._info)
                self._info = None
        elif self._info is None:
            info = self._make_info(addresses, f"{self.name}.{SERVICE_TYPE}")
            # 같은 이름의 서버가 이미 있으면 "이름 (2)"처럼 바꿔서 등록한다
            self._zc.register_service(info, allow_name_change=True)
            self._info = info
        else:
            info = self._make_info(addresses, self._info.name)
            self._zc.update_service(info)
            self._info = info
        self._addresses = addresses
        if addresses:
            log.info("mDNS 광고: %s → %s:%d", self._info.name, ", ".join(addresses), self.port)

    def _watch(self) -> None:
        while not self._stop.wait(self.CHECK_INTERVAL_S):
            try:
                self._publish(lan_ipv4_addresses(self.bind_host))
            except Exception:
                log.exception("mDNS 주소 갱신 실패")

    def stop(self) -> None:
        self._stop.set()
        if self._zc is None:
            return
        try:
            if self._info is not None:
                self._zc.unregister_service(self._info)
        finally:
            self._zc.close()
            self._zc = None


class DnsSdAdvertiser:
    """macOS: `dns-sd -R`를 서버가 사는 동안 띄워 둔다. 프로세스가 끝나면 mDNSResponder가 등록을 거둔다."""

    CHECK_INTERVAL_S = 30

    def __init__(self, name: str, server_id: str, port: int, properties: dict[str, str]):
        self.name = name
        self.port = port
        self.properties = {"id": server_id, **properties}
        self._proc: subprocess.Popen | None = None
        self._stop = threading.Event()
        self._thread: threading.Thread | None = None

    def command(self) -> list[str]:
        txt = [f"{k}={v}" for k, v in self.properties.items()]
        return ["dns-sd", "-R", self.name, "_voxt._tcp", "local", str(self.port), *txt]

    def _spawn(self) -> None:
        self._proc = subprocess.Popen(self.command(), stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL,
                                      stderr=subprocess.DEVNULL)
        log.info("mDNS 광고 (dns-sd): %s._voxt._tcp.local 포트 %d", self.name, self.port)

    def start(self) -> None:
        self._spawn()
        self._thread = threading.Thread(target=self._watch, name="mdns-watch", daemon=True)
        self._thread.start()

    def _watch(self) -> None:
        while not self._stop.wait(self.CHECK_INTERVAL_S):
            if self._proc is not None and self._proc.poll() is not None:
                log.warning("dns-sd가 종료돼 다시 등록합니다 (코드 %s)", self._proc.returncode)
                try:
                    self._spawn()
                except OSError:
                    log.exception("dns-sd 다시 실행 실패")

    def stop(self) -> None:
        self._stop.set()
        if self._proc is not None and self._proc.poll() is None:
            self._proc.terminate()
            try:
                self._proc.wait(timeout=3)
            except subprocess.TimeoutExpired:
                self._proc.kill()


def make_advertiser(name: str, server_id: str, port: int, bind_host: str, properties: dict[str, str]):
    if sys.platform == "darwin" and shutil.which("dns-sd"):
        return DnsSdAdvertiser(name, server_id, port, properties)
    return Advertiser(name, server_id, port, bind_host, properties)
