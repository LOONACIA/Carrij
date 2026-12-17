# Third-party notices

voxt 배포 파일에 들어 있는 다른 사람의 소프트웨어와 그 라이선스.
voxt 자체의 라이선스는 `LICENSE`(MIT).

| 구성 요소 | 들어 있는 곳 | 라이선스 |
|---|---|---|
| .NET 런타임, WPF, Windows Forms | 앱, 서버 | MIT (https://github.com/dotnet/runtime/blob/main/LICENSE.TXT) |
| ONNX Runtime, ONNX Runtime WebGPU EP | 서버 | MIT. 함께 든 구성 요소의 고지: `server/ThirdPartyNotices-onnxruntime.txt` |
| NAudio | 앱 | MIT (https://github.com/naudio/NAudio/blob/master/license.txt) |
| Velopack | 앱, 설치 파일 | MIT (https://github.com/velopack/velopack/blob/develop/LICENSE) |
| CommunityToolkit.Mvvm | 앱 | MIT (https://github.com/CommunityToolkit/dotnet/blob/main/License.md) |
| Avalonia | Mac 앱 | MIT (https://github.com/AvaloniaUI/Avalonia/blob/master/licence.md) |
| Fluent UI System Icons (Microsoft) | Mac 앱 (아이콘 경로) | MIT: `app/Voxt.Ui/Icons/LICENSE-FluentSystemIcons.txt` |
| MaruBuri 글꼴 (네이버) | 앱 | SIL Open Font License 1.1: `Fonts/OFL-MaruBuri.txt` |
| Courier Prime 글꼴 | 앱 | SIL Open Font License 1.1: `Fonts/OFL-CourierPrime.txt` |

## 음성 인식 모델

모델은 배포 파일에 들어 있지 않다. 서버가 처음 시작할 때 Hugging Face에서 받는다.

| 모델 | 라이선스 |
|---|---|
| Cohere Transcribe 2.0 (`CohereLabs/cohere-transcribe-2.0`, ONNX 변환 `onnx-community/cohere-transcribe-2.0-ONNX`) | Apache License 2.0 |
| Cohere Transcribe 2.0 nano (`CohereLabs/cohere-transcribe-2.0-nano`, ONNX 변환 `onnx-community/cohere-transcribe-2.0-nano-ONNX`) | Apache License 2.0 |
