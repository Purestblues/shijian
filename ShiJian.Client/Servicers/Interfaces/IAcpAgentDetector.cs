using System.Collections.Generic;

namespace ShiJian.Client.Servicers.Interfaces;

public sealed record DetectedAcpAgent(
    string Id,
    string DisplayName,
    string Command,
    string Args,
    string ExecutablePath);

public interface IAcpAgentDetector
{
    IReadOnlyList<DetectedAcpAgent> DetectInstalledAgents();
}
