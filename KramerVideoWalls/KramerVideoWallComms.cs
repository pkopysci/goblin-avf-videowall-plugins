using System.Text;

namespace KramerVideoWalls;

internal static class KramerVideoWallComms
{
    private const string Delimiter = "\r\n";
    
    public const string ResponsePattern = @"~(?<devId>\d+)@(?<command>[\w,-]*) (?<data>.*) OK\r\n";
    public const string PresetHeader = "PRST-RCL";
    public const string RouteSourceHeader = "SRC-VID";
    
    public static byte[] CreateLayoutSelectCommand(string presetId)
    {
        var command = $"#{PresetHeader} {presetId}{Delimiter}";
        return Encoding.GetEncoding("ISO-8859-1").GetBytes(command);
    }

    public static byte[] CreateHideShowWindowCommand(string cellId, bool show)
    {
        var showValue = show ? 1 : 0;
        var command = $"#SRC-BLANK {cellId},{showValue}\r\n";
        return Encoding.GetEncoding("ISO-8859-1").GetBytes(command); 
    }
    
    public static byte[] CreateRouteSourceCommand(string cellId, string sourceId)
    {
        var command = $"#{RouteSourceHeader} {cellId},{sourceId}{Delimiter}";
        return Encoding.GetEncoding("ISO-8859-1").GetBytes(command);
    }

    public static string ParseByteResponse(byte[] response)
    {
        return Encoding.GetEncoding("ISO-8859-1").GetString(response);
    }
}