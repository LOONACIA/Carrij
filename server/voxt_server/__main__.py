"""서버 실행. stdout 첫 줄로 `VOXT_LISTENING port=<포트>`를 알린다.

    VOXT_TOKEN=<토큰> python -m voxt_server --model 2.0
    python -m voxt_server --remote                              # 원격 서버: LAN에 알리고 페어링한 기기를 받는다
    python -m voxt_server pair                                  # 원격 서버에 기기를 페어링하는 코드 받기
    python -m voxt_server --model nano --device cpu --no-auth   # 수동 테스트용
    python -m voxt_server --model fake --no-auth                # 모델 없이 곧바로 뜨는 가짜 엔진 (확인용)
"""

from __future__ import annotations

import argparse
import logging
import os
import signal
import socket
import sys

from pathlib import Path

from . import MODEL_ALIASES, __version__, resolve_model_id
from .app import DEFAULT_MAX_BODY, create_app
from .engine import FAKE_MODEL, AsrEngine, FakeAsrEngine


def parse_args(argv: list[str] | None = None) -> argparse.Namespace:
    p = argparse.ArgumentParser(prog="voxt_server", description=__doc__,
                                formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument("--model", default="2.0",
                   help=f"{' | '.join(MODEL_ALIASES)} 또는 Hugging Face 모델 ID. {FAKE_MODEL}: 모델 없는 가짜 엔진 (확인용)")
    p.add_argument("--device", choices=["auto", "cuda", "mps", "cpu"], default="auto",
                   help="auto: CUDA → MPS(Apple Silicon) → CPU")
    p.add_argument("--dtype", choices=["auto", "bfloat16", "float16", "float32"], default="auto")
    p.add_argument("--threads", type=int, help="CPU 추론 스레드 수")
    p.add_argument("--remote", action="store_true",
                   help="원격 서버로 실행: mDNS로 LAN에 알리고 페어링한 기기의 토큰을 받는다. "
                        "--host 기본값 0.0.0.0, --port 기본값 8765")
    p.add_argument("--name", help="원격 서버 이름 (기본값: 컴퓨터 이름)")
    p.add_argument("--state-dir", type=Path, help="원격 서버의 서버 ID·기기 목록 폴더")
    p.add_argument("--host", help="기본값 127.0.0.1 (--remote면 0.0.0.0)")
    p.add_argument("--port", type=int, help="0이면 OS가 빈 포트를 고른다. 기본값 0 (--remote면 8765)")
    p.add_argument("--max-body-mb", type=int, default=DEFAULT_MAX_BODY // (1024 * 1024))
    p.add_argument("--no-auth", action="store_true", help="토큰 확인을 끈다 (수동 테스트용)")
    args = p.parse_args(argv)
    if args.host is None:
        args.host = "0.0.0.0" if args.remote else "127.0.0.1"
    if args.port is None:
        args.port = 8765 if args.remote else 0
    return args


def main(argv: list[str] | None = None) -> None:
    argv = sys.argv[1:] if argv is None else argv
    if argv[:1] == ["pair"]:
        from .pair_cli import main as pair_main
        sys.exit(pair_main(argv[1:]))
    args = parse_args(argv)
    os.environ.setdefault("HF_HUB_DISABLE_PROGRESS_BARS", "1")
    # MPS가 지원하지 않는 연산은 오류 대신 CPU로 처리 (torch를 import하기 전에 설정해야 한다)
    os.environ.setdefault("PYTORCH_ENABLE_MPS_FALLBACK", "1")
    logging.basicConfig(level=logging.INFO, stream=sys.stderr,
                        format="%(asctime)s %(levelname)s %(name)s: %(message)s")
    token = os.environ.get("VOXT_TOKEN") or None
    if token is None and not args.no_auth and not args.remote:
        sys.exit("VOXT_TOKEN 환경 변수가 필요합니다 (수동 테스트는 --no-auth).")

    state = None
    name = None
    if args.remote and not args.no_auth:
        from .advertise import default_server_name
        from .pairing import StateDir, default_state_dir
        state = StateDir(args.state_dir or default_state_dir())
        name = (args.name or "").strip() or default_server_name()

    import uvicorn  # 모델보다 먼저 포트를 열기 위해 무거운 import는 로딩 스레드에서 한다

    if args.model == FAKE_MODEL:
        engine = FakeAsrEngine()
    else:
        engine = AsrEngine(resolve_model_id(args.model), args.device, args.dtype, args.threads)
    app = create_app(engine, token=None if args.no_auth else token, max_body=args.max_body_mb * 1024 * 1024,
                     state=state, server_name=name)

    sock = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
    sock.bind((args.host, args.port))
    sock.listen(16)  # uvicorn이 받기 전에 들어온 연결은 대기열에 남는다
    port = sock.getsockname()[1]
    print(f"VOXT_LISTENING port={port}", flush=True)

    advertiser = None
    if state is not None:
        from .advertise import make_advertiser
        advertiser = make_advertiser(name, state.server_id(), port, args.host,
                                     {"v": __version__, "model": args.model})
        try:
            advertiser.start()
        except Exception:
            # 광고가 안 돼도 주소를 직접 입력하면 쓸 수 있으므로 서버는 계속 띄운다
            logging.getLogger("voxt").exception("mDNS 광고 실패")
            advertiser = None

    engine.start_loading()
    # timeout_keep_alive: uvicorn 기본값 5초는 voxt 앱의 상태 확인 주기(5초)와 겹쳐서, 앱이 서버가 막 닫은
    # 연결을 다시 쓰다 실패하는 일이 생긴다 (앱은 2초 넘게 쉰 연결을 쓰지 않게 따로 막아 둠)
    config = uvicorn.Config(app, log_level="warning", access_log=False, lifespan="off", timeout_keep_alive=30)
    # SIGTERM(kill, 시스템 종료)은 일부러 끈 것이라 종료 코드 0으로 끝낸다. uvicorn은 정상 종료를 마친 뒤
    # 받은 신호를 원래 처리기로 다시 보내는데, 기본 처리기면 신호로 죽어(143) Mac의 launchd가 비정상 종료로 보고
    # 다시 띄운다 (KeepAlive: SuccessfulExit=false). 오류·SIGKILL로 죽으면 그대로 다시 띄워진다
    signal.signal(signal.SIGTERM, lambda *_: sys.exit(0))
    try:
        uvicorn.Server(config).run(sockets=[sock])
    finally:
        if advertiser is not None:
            advertiser.stop()


if __name__ == "__main__":
    main()
