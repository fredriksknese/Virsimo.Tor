using System.Text;
using AspNetCore.Tor;

namespace AspNetCore.Tor.Tests;

// Covers the Tor control protocol reply format: mid lines ('-'), data blocks ('+')
// with dot-stuffing, and the final line (' '). See control-spec section 2.3.
public class TorResponseParsingTests
{
    private static Task<TorResponse> Parse(string raw) =>
        TorService.ReadReply(new StreamReader(new MemoryStream(Encoding.ASCII.GetBytes(raw))));

    [Fact]
    public async Task Reads_single_line_reply()
    {
        var response = await Parse("250 OK\r\n");

        Assert.Equal(250, response.Code);
        Assert.True(response.IsSuccess());
        Assert.Equal(["OK"], response.Lines);
    }

    [Fact]
    public async Task Reads_all_mid_lines_before_the_final_line()
    {
        var response = await Parse(
            "250-ServiceID=abcd1234\r\n" +
            "250-PrivateKey=ED25519-V3:deadbeef==\r\n" +
            "250 OK\r\n");

        Assert.Equal(250, response.Code);
        Assert.Equal(["ServiceID=abcd1234", "PrivateKey=ED25519-V3:deadbeef==", "OK"], response.Lines);
        Assert.Equal("abcd1234", response.LineValueOnly("ServiceID="));
    }

    [Fact]
    public async Task Reads_data_block_and_undoes_dot_stuffing()
    {
        var response = await Parse(
            "250+config-text=\r\n" +
            "ControlPort 9051\r\n" +
            "..hidden dot line\r\n" +
            "SocksPort 9050\r\n" +
            ".\r\n" +
            "250 OK\r\n");

        Assert.Equal(
            "ControlPort 9051\n.hidden dot line\nSocksPort 9050",
            response.LineValueOnly("config-text="));
    }

    [Fact]
    public async Task Reports_error_codes()
    {
        var response = await Parse("515 Authentication failed: Password did not match\r\n");

        Assert.Equal(515, response.Code);
        Assert.False(response.IsSuccess());
        Assert.True(response.IsError());
    }

    [Fact]
    public async Task Throws_when_the_connection_ends_mid_reply()
    {
        var error = await Assert.ThrowsAsync<Exception>(() => Parse("250-partial\r\n"));

        Assert.Contains("No response", error.Message);
    }

    [Fact]
    public async Task Throws_on_an_unterminated_data_block()
    {
        var error = await Assert.ThrowsAsync<Exception>(() => Parse("250+x=\r\ndata\r\n"));

        Assert.Contains("Unterminated data block", error.Message);
    }

    [Fact]
    public async Task Throws_on_a_line_that_is_not_a_reply()
    {
        var error = await Assert.ThrowsAsync<Exception>(() => Parse("HTTP/1.1 200 OK\r\n"));

        Assert.Contains("Invalid response", error.Message);
    }
}
