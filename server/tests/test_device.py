from types import SimpleNamespace

import pytest

from voxt_server.engine import resolve_device


def fake_torch(cuda: bool, mps: bool | None):
    backends = SimpleNamespace() if mps is None else SimpleNamespace(mps=SimpleNamespace(is_available=lambda: mps))
    return SimpleNamespace(cuda=SimpleNamespace(is_available=lambda: cuda), backends=backends)


@pytest.mark.parametrize("cuda,mps,expected", [
    (True, False, "cuda"),
    (True, True, "cuda"),
    (False, True, "mps"),
    (False, False, "cpu"),
    (False, None, "cpu"),  # mps 백엔드가 없는 torch 빌드
])
def test_auto_prefers_cuda_then_mps_then_cpu(cuda, mps, expected):
    assert resolve_device("auto", fake_torch(cuda, mps)) == expected


def test_explicit_device_must_be_available():
    with pytest.raises(RuntimeError, match="MPS"):
        resolve_device("mps", fake_torch(True, False))
    with pytest.raises(RuntimeError, match="CUDA"):
        resolve_device("cuda", fake_torch(False, True))
    assert resolve_device("cpu", fake_torch(True, True)) == "cpu"
    assert resolve_device("mps", fake_torch(False, True)) == "mps"
