namespace AspNetCore.Tor;

internal class TorResponse
{
    public int Code { get; }
    public string[] Lines { get; }

    public TorResponse(int Code, string[] Lines)
    {
        this.Code = Code;
        this.Lines = Lines;
    }
    public bool IsSuccess()
    {
        return this.Code >= 200 && this.Code < 300;
    }
    public bool IsError()
    {
        return this.Code >= 400;
    }
    private string FirstLine(string prefix)
    {
        foreach (var line in this.Lines)
        {
            if (line.StartsWith(prefix))
            {
                return line.Substring(prefix.Length);
            }
        }
        return "";
    }
    public string Line(string prefix)
    {
        var line = FirstLine(prefix);
        if (string.IsNullOrEmpty(line))
        {
            throw new Exception($"Expected line with prefix '{prefix}' not found in response.");
        }
        return line;
    }
    public string LineValueOnly(string prefix)
    {
        var line = FirstLine(prefix);
        if (string.IsNullOrEmpty(line))
        {
            throw new Exception($"Expected line with prefix '{prefix}' not found in response.");
        }
        return line;
    }
}
