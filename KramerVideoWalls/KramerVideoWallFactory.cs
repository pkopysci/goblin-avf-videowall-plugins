using System.Text;
using goblin_tools.Logging;
using goblin_tools.Logging.LoggingTypes;
using KramerVideoWalls.DataObjects;
using Newtonsoft.Json;

namespace KramerVideoWalls;

internal static class KramerVideoWallFactory
{
    public static bool TryReadConfig(string filePath, out KramerConfigData configData)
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
                    nameof(KramerVideoWallFactory),
                    $"Config file {filePath}  does not contain config information.");
                
                configData = new KramerConfigData();
                return false;
            }

            var readData = JsonConvert.DeserializeObject<KramerConfigData>(builder.ToString());
            if (readData == null)
            {
                Logger.Error(
                    LogServiceTypes.Hardware,
                    LogDeviceTypes.VideoWall,
                    nameof(KramerVideoWallFactory),
                    $"Failed  to deserialize data contain in {filePath}.");
                
                configData = new KramerConfigData();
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
                nameof(KramerVideoWallFactory),
                $"TryReadConfig({filePath}) - {exception.Message}");
            
            configData = new KramerConfigData();
            return false;
        }
    }
}