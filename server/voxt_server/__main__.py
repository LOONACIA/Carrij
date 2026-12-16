"""서버 실행. stdout 첫 줄로 `VOXT_LISTENING port=<포트>`를 알린다.

    VOXT_TOKEN=<토큰> python -m voxt_server --model 2.0
    python -m voxt_server --model nano --device cpu --no-auth   # 수동 테스트용
"""

from __future__ import annotations

import argparse
import logging
import os
import socket
import sys

from . import MODEL_ALIASES, resolve_model_id
from .app import DEFAULT_MAX_BODY, create_app
from .engine import AsrEngine


def parse_args(argv: list[str] | None = None) -> argparse.Namespace:
    p = argparse.ArgumentParser(prog="voxt_server", description=__doc__,
                                formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument("--model", default="2.0", help=f"{' | '.join(MODEL_ALIASES)} 또는 Hugging Face 모델 ID")
    p.add_argument("--device", choices=["auto", "cuda", "mps", "cpu"], default="auto",
                   help="auto: CUDA → MPS(Apple Silicon) → CPU")
    p.add_argument("--dtype", choices=["auto", "bfloat16", "float16", "float32"], default="auto")
    p.add_argument("--threads", type=int, help="CPU 추론 스레드 수")
    p.add_argument("--host", default="127.0.0.1")
    p.add_argument("--port", type=int, default=0, help="0이면 OS가 빈 포트를 고른다")
    p.add_argument("--max-body-mb", type=int, default=DEFAULT_MAX_BODY // (1024 * 1024))
    p.add_argument("--no-auth", action="store_true", help="토큰 확인을 끈다 (수동 테스트용)")
    return p.parse_args(argv)


def main(argv: list[str] | None = None) -> None:
    args = parse_args(argv)
    os.environ.setdefault("HF_HUB_DISABLE_PROGRESS_BARS", "1")
    # MPS가 지원하지 않는 연산은 오류 대신 CPU로 처리 (torch를 import하기 전에 설정해야 한다)
    os.environ.setdefault("PYTORCH_ENABLE_MPS_FALLBACK", "1")
    logging.basicConfig(level=logging.INFO, stream=sys.stderr,
                        format="%(asctime)s %(levelname)s %(name)s: %(message)s")
    token = os.environ.get("VOXT_TOKEN") or None
    if token is None and not args.no_auth:
        sys.exit("VOXT_TOKEN 환경 변수가 필요합니다 (수동 테스트는 --no-auth).")

    import uvicorn  # 모델보다 먼저 포트를 열기 위해 무거운 import는 로딩 스레드에서 한다

    engine = AsrEngine(resolve_model_id(args.model), args.device, args.dtype, args.threads)
    app = create_app(engine, token=None if args.no_auth else token, max_body=args.max_body_mb * 1024 * 1024)

    sock = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
    sock.bind((args.host, args.port))
    sock.listen(16)  # uvicorn이 받기 전에 들어온 연결은 대기열에 남는다
    port = sock.getsockname()[1]
    print(f"VOXT_LISTENING port={port}", flush=True)

    engine.start_loading()
    # timeout_keep_alive: uvicorn 기본값 5초는 voxt 앱의 상태 확인 주기(5초)와 겹쳐서, 앱이 서버가 막 닫은
    # 연결을 다시 쓰다 실패하는 일이 생긴다 (앱은 2초 넘게 쉰 연결을 쓰지 않게 따로 막아 둠)
    config = uvicorn.Config(app, log_level="warning", access_log=False, lifespan="off", timeout_keep_alive=30)
    uvicorn.Server(config).run(sockets=[sock])


if __name__ == "__main__":
    main()
