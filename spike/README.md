# 1단계: 모델 검증 스파이크

`docs/DESIGN.md` §6.1의 검증 항목을 직접 녹음한 목소리로 확인한다.

## 1. 녹음

`voxt` 폴더에서:

```powershell
uv run --project server --group spike python spike/record_gui.py   # 창 버전 (Claude Code의 ! 명령에서도 동작)
uv run --project server --group spike python spike/record.py       # 터미널 버전 (직접 연 터미널에서만)
```

- `spike/sentences.py`의 문장 13개를 차례로 보여준다
- 창 버전: Space=녹음 시작/종료(종료하면 바로 저장), Enter=다음, R=다시 녹음, S=건너뛰기, Esc=녹음 취소. 한글 입력 상태에서는 R/S 대신 버튼을 쓴다
- 터미널 버전: Enter로 녹음 시작·종료, 녹음 뒤 Enter=저장, `r`=다시 녹음, `s`=건너뛰기
- 일부만 다시 녹음: `--only mixed_auth long`
- 평소 프롬프트를 자유롭게 말해 보기: `--free 이름` (채점 기준 없이 결과만 확인)
- 마이크 목록: `--list-devices`, 특정 마이크: `--device 번호`

녹음은 `spike/samples/`에 저장되며 git에 올라가지 않는다.

## 2. 인식 비교

```powershell
# 데스크톱 GPU, 2.0
uv run --project server python spike/transcribe_matrix.py

# CPU, nano (노트북 대신 데스크톱 CPU로 가늠. --threads로 코어 수 제한)
uv run --project server python spike/transcribe_matrix.py --model nano --device cpu
uv run --project server python spike/transcribe_matrix.py --model nano --device cpu --dtype float32 --threads 4
```

각 샘플을 언어(`auto`/`ko`) × 전사 모드(`clean`/`verbatim`) 4가지 조합으로 인식하고
`spike/results/`에 보고서(.md)와 원자료(.json)를 만든다.

## 보고서에서 볼 것

| 검증 항목 | 볼 곳 |
|---|---|
| 영어 용어가 알파벳으로 나오는지 | 요약의 "영어 용어", 샘플별 "놓친 영어 용어" |
| `clean`이 한국어 군더더기를 지우는지 | `filler` 샘플의 clean / verbatim 결과 비교 |
| 부정어·숫자가 사라지지 않는지 | "필수 표현" |
| 짧은 클립에서 `auto`가 불안정한지 | `short_*` 샘플의 auto / ko 비교 |
| 35초 분할 경계의 누락·중복 | `long` 샘플 결과 |
| 무음에서 텍스트를 만들지 않는지 | "무음 출력" |
| 지연 시간 | "시간" 표와 "평균 지연", "평균 RTF" |

## Mac 측정 (설계 §6.6.3)

원격 서버로 쓸 Mac에서 MPS·CPU와 dtype별로 재고 데스크톱 CUDA 결과와 비교한다. 준비(샘플·기준 결과 복사)는 `server/deploy/macos/README.md`의 "측정".

```sh
sh spike/mac_benchmark.sh                     # mps bf16·fp16·fp32, cpu fp32 → 비교 표
python spike/compare_results.py <기준.json> <비교.json>...   # 결과 파일끼리 직접 비교
```

`compare_results.py`는 모든 파일에 공통으로 있는 샘플·언어·모드만 비교하고, 기준과 글자가 달라진 결과를 모아 보여 준다.
