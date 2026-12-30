using System.Text;
using goblin_tools.Logging;
using goblin_tools.Logging.LoggingTypes;
using GoblinDomain.Data.RoutingData;
using Newtonsoft.Json;

namespace VideoWallEmulation;

internal class ConfigData
{
    public List<Source> Sources { get; init; } = [];
    public List<EmulatedCanvas> Canvases { get; init; } = [];
}

internal static class WallData
{
    
    public static bool TryReadConfig(string filePath, out ConfigData configData)
    {
        try
        {
            var builder = new StringBuilder();
            using StreamReader reader = new(filePath);
            while (reader.ReadLine() is { } line)
            {
                builder.AppendLine(line);
            }

            var rawData = builder.ToString();
            if (string.IsNullOrEmpty(rawData))
            {
                Logger.Error(
                    LogServiceTypes.Hardware,
                    LogDeviceTypes.VideoWall,
                    nameof(WallData),
                    $"Config file {filePath}  does not contain config information.");
                
                configData = new ConfigData();
                return false;
            }

            var readData = JsonConvert.DeserializeObject<ConfigData>(builder.ToString());
            if (readData == null)
            {
                Logger.Error(
                    LogServiceTypes.Hardware,
                    LogDeviceTypes.VideoWall,
                    nameof(WallData),
                    $"failed to deserialize data contain in {filePath}.");
                
                configData = new ConfigData();
                return false;
            }

            configData = readData;
            return true;
        }
        catch (Exception exception)
        {
            Logger.Error(
                LogServiceTypes.Hardware,
                LogDeviceTypes.VideoWall,
                nameof(WallData),
                $"TryReadConfig() - error: {exception.Message}");
            
            configData = new ConfigData();
            return false;
        }
    }
}