using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Voxt.Server;

namespace Voxt.Tests;

public class ConnectionErrorTests
{
    [Fact]
    public void Timeout_is_described_instead_of_task_canceled()
    {
        var text = TranscriptionClient.DescribeError(new TaskCanceledException("A task was canceled."));
        Assert.Contains("시간 초과", text);
        Assert.DoesNotContain("canceled", text);
    }

    [Theory]
    [InlineData(SocketError.ConnectionRefused, "연결 거부")]
    [InlineData(SocketError.HostNotFound, "주소를 찾을 수 없습니다")]
    [InlineData(SocketError.NetworkUnreachable, "네트워크가 없습니다")]
    [InlineData(SocketError.TimedOut, "시간 초과")]
    public void Socket_errors_inside_http_exception_are_described(SocketError code, string expected)
    {
        var ex = new HttpRequestException("english message", new SocketException((int)code));
        Assert.Contains(expected, TranscriptionClient.DescribeError(ex));
    }

    [Fact]
    public void Server_error_message_is_kept()
    {
        var ex = new HttpRequestException("토큰이 없거나 틀렸습니다. (401)");
        Assert.Equal("토큰이 없거나 틀렸습니다. (401)", TranscriptionClient.DescribeError(ex));
        Assert.Contains("형식", TranscriptionClient.DescribeError(new JsonException()));
    }

    [Fact]
    public async Task Closed_port_reports_refused_or_timeout()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop(); // 방금 비운 포트: 아무도 듣지 않는다

        using var client = new TranscriptionClient();
        var ex = await Assert.ThrowsAnyAsync<Exception>(() =>
            client.GetHealthAsync(new ServerEndpoint(new Uri($"http://127.0.0.1:{port}/"), null), CancellationToken.None));
        var text = TranscriptionClient.DescribeError(ex);
        Assert.True(text.Contains("연결 거부") || text.Contains("시간 초과"), text);
    }
}
