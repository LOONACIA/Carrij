"""검증용 낭독 문장 목록.

각 항목:
- id: 파일 이름 (spike/samples/<id>.wav)
- category: 결과 집계용 분류
- read: 화면에 보여주고 사용자가 읽을 문장
- ref: 채점 기준 문장 (clean 모드가 내야 할 결과). 없으면 read와 같음
- note: 읽을 때 지시사항
- must: 결과에 반드시 있어야 하는 표현 (공백 무시하고 비교)
"""

SENTENCES = [
    # --- 4초 미만 짧은 클립: 언어 자동 감지가 불안정한 구간 ---
    {"id": "short_useeffect", "category": "short",
     "read": "useEffect 정리해줘"},
    {"id": "short_korean", "category": "short",
     "read": "테스트 돌려줘"},
    {"id": "short_git", "category": "short",
     "read": "git status 확인해줘"},

    # --- 한국어 + 영어 기술 용어 혼용 ---
    {"id": "mixed_auth", "category": "mixed",
     "read": "src 폴더에 있는 auth middleware를 refactor해서 JWT 검증 로직을 별도 함수로 분리해줘."},
    {"id": "mixed_react", "category": "mixed",
     "read": "이 컴포넌트에서 useEffect 의존성 배열이 잘못된 것 같은데, useCallback으로 감싸서 무한 렌더링 문제를 고쳐줘."},
    {"id": "mixed_fastapi", "category": "mixed",
     "read": "FastAPI 서버에 health check endpoint를 추가하고, pytest로 테스트 코드도 작성해줘."},
    {"id": "mixed_config", "category": "mixed",
     "read": "package.json에서 TypeScript 버전을 올리고 tsconfig의 strict 옵션을 켜줘."},
    {"id": "mixed_numbers", "category": "mixed",
     "read": "포트를 8080에서 3000으로 바꾸고 타임아웃을 30초로 늘려줘.",
     "must": ["8080", "3000", "30초"]},

    # --- 부정어: clean 모드가 '말고', '하지 마'를 지우지 않는지 ---
    {"id": "negation", "category": "negation",
     "read": "이 파일은 수정하지 말고, 대신 README에 사용법만 추가해줘. 커밋은 하지 마.",
     "must": ["수정하지말고", "하지마"]},

    # --- 영어 위주 ---
    {"id": "english", "category": "english",
     "read": "Refactor the token refresh logic and add unit tests for the expired token case."},

    # --- 군더더기: clean이 지우는지, verbatim이 남기는지 ---
    {"id": "filler", "category": "filler",
     "read": "음, 그러니까 이 함수에서, 어, 에러 처리가 빠져 있으니까, 그, try catch를 추가해줘.",
     "ref": "그러니까 이 함수에서 에러 처리가 빠져 있으니까 try catch를 추가해줘.",
     "note": "쉼표 자리에서 '음', '어', '그'를 자연스럽게 말하세요."},

    # --- 35초를 넘는 긴 클립: 자동 분할 경계에서 누락·중복이 없는지 ---
    {"id": "long", "category": "long",
     "read": (
         "지금 작업할 내용을 순서대로 설명할게. 먼저 server 폴더에 있는 FastAPI 앱에서 "
         "transcription endpoint가 받는 요청 크기를 16메가바이트로 제한해줘. 그다음에 "
         "multipart 파서가 업로드 파일을 디스크에 쓰지 않도록 spool 크기를 올리고, 이 동작을 "
         "확인하는 pytest 테스트를 하나 추가해줘. 테스트에서는 실제 모델을 불러오지 말고 "
         "mock으로 대체해. 마지막으로 README에 설치 방법과 uv sync 명령어를 정리해주고, "
         "작업이 끝나면 변경한 파일 목록이랑 테스트 결과를 요약해서 알려줘. 커밋은 내가 "
         "확인한 다음에 할 거니까 아직 하지 마."
     ),
     "must": ["불러오지말고", "아직하지마"],
     "note": "평소 말하는 속도로 읽으세요. 40초 이상이면 좋습니다."},

    # --- 무음: 텍스트가 생성되지 않아야 함 ---
    {"id": "silence", "category": "silence",
     "read": "", "ref": "",
     "note": "아무 말도 하지 말고 5초 정도 조용히 있다가 Enter를 누르세요."},
]
