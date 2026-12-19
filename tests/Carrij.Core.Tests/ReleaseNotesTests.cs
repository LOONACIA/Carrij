namespace Carrij.Tests;

/// <summary>업데이트 카드의 릴리스 노트 요약 (설계 §7.2): 화면 언어 부분의 첫 목록, 항목마다 첫 문장, 마크다운 없이.</summary>
public sealed class ReleaseNotesTests
{
    // 0.2.0 릴리스 본문의 모양 그대로 (영어 --- 한국어, 머리 문단, 목록, 굵은 문단, 둘째 목록)
    private const string Body = """
        Windows now transcribes on the GPU. For setup and usage, see the [README](https://github.com/LOONACIA/Carrij#readme).

        - **GPU on Windows**: Carrij runs the model on the GPU. On a desktop NVIDIA GPU it is 2 to 3 times faster (4.3 s → 1.5 s)
        - **Choose the device**: Settings → Advanced → Run on: Auto / CPU. Pick CPU if your integrated graphics is slower
        - PCs with a GPU are now recommended the 2.0 model
        - Fourth item

        **Updating from 0.1.0 on Windows**: Carrij downloads the GPU version of the model.

        - Windows: download `carrij-app-win-Setup.exe`, or update from Settings

        ---

        이제 Windows도 GPU로 받아씁니다. 설치와 사용법은 [README](https://github.com/LOONACIA/Carrij/blob/main/README.ko.md)를 확인하세요.

        - **Windows GPU**: GPU(NVIDIA, AMD, Intel)로 모델을 돌립니다. CPU보다 2~3배 빠릅니다(4.3초 → 1.5초)
        - **장치 고르기**: 설정 → 고급 → 실행 장치에서 자동 / CPU를 고릅니다. 내장 그래픽이 느리면 CPU를 고르세요

        **Windows에서 0.1.0을 쓰다가 업데이트하면**: GPU용 모델 파일을 받습니다.

        - Windows: `carrij-app-win-Setup.exe`를 받거나 설정 창에서 업데이트하세요
        """;

    [Fact]
    public void Korean_takes_the_first_list_after_the_divider()
    {
        Assert.Equal(
            ["Windows GPU: GPU(NVIDIA, AMD, Intel)로 모델을 돌립니다.", "장치 고르기: 설정 → 고급 → 실행 장치에서 자동 / CPU를 고릅니다."],
            ReleaseNotes.Summarize(Body, "ko"));
    }

    [Fact]
    public void English_takes_the_first_list_before_the_divider_up_to_three()
    {
        Assert.Equal(
            ["GPU on Windows: Carrij runs the model on the GPU.", "Choose the device: Settings → Advanced → Run on: Auto / CPU.", "PCs with a GPU are now recommended the 2.0 model"],
            ReleaseNotes.Summarize(Body, "en"));
    }

    [Fact]
    public void Notes_without_a_divider_or_list()
    {
        Assert.Equal(["Fixed [the hotkey"], ReleaseNotes.Summarize("Intro\r\n\r\n* Fixed [the hotkey\r\n", "ko"));
        Assert.Empty(ReleaseNotes.Summarize("Just a paragraph.", "en"));
        Assert.Empty(ReleaseNotes.Summarize(null, "en"));
    }

    [Fact]
    public void Body_from_the_github_release_json()
    {
        Assert.Equal("- a", ReleaseNotes.BodyFromJson("""{"tag_name":"v0.2.0","body":"- a"}"""));
        Assert.Null(ReleaseNotes.BodyFromJson("""{"tag_name":"v0.2.0","body":null}"""));
    }
}
