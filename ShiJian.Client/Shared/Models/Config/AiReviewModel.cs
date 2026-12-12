namespace ShiJian.Client.Shared.Models.Config;

public class AiReviewModel
{
    public bool Enabled { get; set; }

    public string Provider { get; set; } = "openai";

    public string Endpoint { get; set; } = "https://api.openai.com/v1";

    public string Model { get; set; } = "gpt-4o-mini";

    public string AcpCommand { get; set; } = string.Empty;

    public string AcpArgs { get; set; } = string.Empty;
}
