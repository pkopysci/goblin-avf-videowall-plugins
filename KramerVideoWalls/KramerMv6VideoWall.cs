
using Crestron.SimplSharp;
using System.Text.RegularExpressions;
using goblin_tools.DataObjects;
using goblin_tools.FileOps;
using goblin_tools.GenericEventArgs;
using goblin_tools.Logging;
using goblin_tools.Logging.LoggingTypes;
using goblin_tools.NetComs;
using GoblinDomain.Data.RoutingData;
using GoblinHardware.BaseDevice;
using GoblinHardware.VideoWallDevices;
using KramerVideoWalls.DataObjects;

namespace KramerVideoWalls;

public class KramerMv6VideoWall : BaseDevice, IVideoWallDevice, IDisposable
{
    private readonly Dictionary<string, Action<string>> _responseHandlers = [];
    private readonly ListBuffer<byte> _responseBuffer = new();

    private KramerVideoWallCanvas _canvas = new ();
    private Net8TcpClient? _client;
    private CTimer? _rxTimer;
    private bool _disposed;
    private string _hostname = string.Empty;
    private int _port;

    public KramerMv6VideoWall()
    {
        _responseHandlers.Add(KramerVideoWallComms.PresetHeader, HandleLayoutResponse);
        _responseHandlers.Add(KramerVideoWallComms.RouteSourceHeader, HandleRouteResponse);
        Manufacturer = "Kramer";
        Model = "MV-6";
    }

    public event EventHandler<GenericSingleEventArgs<string>>? VideoWallLayoutChanged;
    public event EventHandler<GenericDualEventArgs<string, string>>? VideoWallCellSourceChanged;

    public IReadOnlyList<VideoWallCanvas> Canvases => [_canvas];
    public IReadOnlyList<Source> Sources { get; private set; } = [];
    public override bool IsOnline => _client?.Connected ?? false;

    ~KramerMv6VideoWall()
    {
        Dispose(false);
    }

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    public void Initialize(string hostname, int port, string id, string label, string username, string password)
    {
        IsInitialized = false;
        Sources = [];

        _hostname = hostname;
        _port = port;
        Id = id;
        Label = label;

        _client?.Disconnect();
        _client?.Dispose();
        _responseBuffer.RemoveByLength(_responseBuffer.Count);

        _client = new Net8TcpClient(hostname, port) { EnableReconnect = true };


        var filePath = $"{DirectoryHelper.GetUserFolder()}/{Id}-config.json";
        if (KramerVideoWallFactory.TryReadConfig(filePath, out var configData))
        {
            Sources = configData.Sources.AsReadOnly();
            if (configData.Canvases.Count > 0)
            {
                // MV-6 only supports 1 canvas output.
                _canvas = configData.Canvases[0];
            }

            SubscribeClient();
            IsInitialized = true;
        }
    }

   public override void Connect()
    {
        if (!CheckInitialized(nameof(Connect)) || _client is not { Connected: false }) return;
        _client.EnableReconnect = true;
        _client.Connect();
    }

    public override void Disconnect()
    {
        if (!CheckInitialized(nameof(Disconnect)) || _client is not { Connected:true }) return;
        _client.EnableReconnect = false;
        _client.Disconnect();
    }

    public void SetActiveLayout(string canvasId, string layoutId)
    {
        if (!CheckInitAndOnline(nameof(SetActiveLayout))) return;
        if (!_canvas.Layouts.Any(x => x.Id.Equals(layoutId)))
        {
            Logger.Error(
                LogServiceTypes.Hardware,
                LogDeviceTypes.VideoWall,
                Id,
                $"SetActive Layout - Layout not found: {layoutId}");
            return;
        }

        var layout = _canvas.Layouts.FirstOrDefault(x => x.Id.Equals(layoutId));
        if (layout == null) return;

        var commandBytes = KramerVideoWallComms.CreateLayoutSelectCommand(layoutId);
        Send(commandBytes);
    }

    public string GetActiveLayoutId(string canvasId)
    {
        if (!CheckInitAndOnline(nameof(GetActiveLayoutId))) return string.Empty;
        return _canvas.ActiveLayoutId;
    }

    public void SetCellSource(string canvasId, string cellId, string sourceId)
    {
        if (!CheckInitAndOnline(nameof(SetCellSource))) return;
        if (!_canvas.TryGetCell(cellId, out _))
        {
            Logger.Error(
                LogServiceTypes.Hardware,
                LogDeviceTypes.VideoWall,
                Id,
                $"SetCellSource() - Cell not found: {cellId}");
            return;
        }

        if (!Sources.Any(x => x.Id.Equals(sourceId)))
        {
            Logger.Error(
                LogServiceTypes.Hardware,
                LogDeviceTypes.VideoWall,
                Id,
                $"SetCellSource() - Source not found: {cellId}");
            return;
        }

        var command = KramerVideoWallComms.CreateRouteSourceCommand(cellId, sourceId);
        Send(command);
    }

    public string GetCellSourceId(string canvasId, string cellId)
    {
        if (!CheckInitAndOnline(nameof(GetCellSourceId))) return string.Empty;
        if (!_canvas.TryGetCell(cellId, out var cell))
        {
            Logger.Error(
                LogServiceTypes.Hardware,
                LogDeviceTypes.VideoWall,
                Id,
                $"GetCellSourceId() - Cell not found: {cellId}");
            return string.Empty;
        }

        return cell.SourceId;
    }

    private void Dispose(bool disposing)
    {
        if (_disposed) return;
        if (disposing)
        {
            _rxTimer?.Dispose();
            _client?.Disconnect();
            UnsubscribeClient();
            _client?.Dispose();
        }

        _disposed = true;
    }

    private void OnConnectCallback(object? sender, EventArgs eventArgs)
    {
        try
        {
            Logger.Debug(
                LogServiceTypes.Hardware,
                LogDeviceTypes.VideoWall,
                Id,
                $"OnConnectCallback() - Connected: {IsOnline}");
            NotifyOnlineStatus();
        }
        catch (Exception e)
        {
            Logger.Error(
                LogServiceTypes.Hardware,
                LogDeviceTypes.VideoWall,
                Id,
                $"OnConnectCallback() - Error: {e.Message}");
        }
    }

    private void ClientOnStatusChanged(object? sender, EventArgs arg) =>  NotifyOnlineStatus();

    private void ClientOnConnectionFailed(object? sender, GenericSingleEventArgs<Exception> e)
    {
        Logger.Error(
            LogServiceTypes.Hardware,
            LogDeviceTypes.VideoWall,
            Id,
            $"Failed to connect : {e.Arg.Message}");
        NotifyOnlineStatus();
    }

    private void DataReceiveHandler(object? sender, GenericSingleEventArgs<byte[]> genericSingleEventArgs)
    {
        _rxTimer?.Stop();
        try
        {
            _responseBuffer.AddItems(genericSingleEventArgs.Arg);
            if (!_responseBuffer.CheckExists([0x0D, 0x0A])) return;

            var responseBytes = _responseBuffer.RemoveByDelimiter(0x0A);
            var responseString = KramerVideoWallComms.ParseByteResponse(responseBytes.ToArray());
            HandleResponse(responseString);
        }
        catch (Exception e)
        {
            Logger.Error(
                LogServiceTypes.Hardware,
                LogDeviceTypes.VideoWall,
                Id,
                $"DataReceiveHandler() - Error: {e.Message}");
        }
    }

    private bool CheckInitialized(string callingMethodName)
    {
        if (!IsInitialized)
        {
            Logger.Error(
                LogServiceTypes.Hardware,
                LogDeviceTypes.VideoWall,
                Id,
                $"{callingMethodName}() - Call Initialize() first");
        }

        return IsInitialized;
    }

    private bool CheckInitAndOnline(string callingMethodName)
    {
        if (!CheckInitialized(callingMethodName)) return false;
        if (!IsOnline)
        {
            Logger.Error(
                LogServiceTypes.Hardware,
                LogDeviceTypes.VideoWall,
                Id,
                $"{callingMethodName}() - Device not connected.");
            return false;
        }

        return true;
    }

    private void HandleResponse(string responseString)
    {
        var match = Regex.Match(responseString, KramerVideoWallComms.ResponsePattern);
        if (!match.Success) return;

        if (!_responseHandlers.TryGetValue(match.Groups["command"].Value, out var handler)) return;
        handler.Invoke(match.Groups["data"].Value);
    }

    private void HandleLayoutResponse(string data)
    {
        Logger.Debug(
            LogServiceTypes.Hardware,
            LogDeviceTypes.VideoWall,
            Id,
            $"HandleLayoutResponse({data})");
        try
        {
            if (!_canvas.Layouts.Any(x=>x.Id.Equals(data)))
            {
                Logger.Error(
                    LogServiceTypes.Hardware,
                    LogDeviceTypes.VideoWall,
                    Id,
                    $"HandleLayoutResponse() - no layout found with id {data}.");

                return;
            }

            _canvas.ActiveLayoutId = data;
            var temp = VideoWallLayoutChanged;
            temp?.Invoke(this, new GenericSingleEventArgs<string>(_canvas.Id));
        }
        catch (Exception e)
        {
            Logger.Error(
                LogServiceTypes.Hardware,
                LogDeviceTypes.VideoWall,
                Id,
                $"HandleLayoutResponse() - Error: {e.Message}");
        }
    }

    private void HandleRouteResponse(string data)
    {
        Logger.Debug(
            LogServiceTypes.Hardware,
            LogDeviceTypes.VideoWall,
            Id,
            $"HandleRouteResponse({data})");
        try
        {
            var responseData = data.Split(',');
            if (responseData.Length != 2)
            {
                Logger.Error(
                    LogServiceTypes.Hardware,
                    LogDeviceTypes.VideoWall,
                    Id,
                    $"HandleRouteResponse() - {data} format is wrong.");
                return;
            }

            if (!_canvas.TryGetCell(responseData[0], out var cell))
            {
                Logger.Error(
                    LogServiceTypes.Hardware,
                    LogDeviceTypes.VideoWall,
                    Id,
                    $"HandleRouteResponse({data}) - No cell with id {responseData[0]} on active layout.");
                return;
            }

            if (!Sources.Any(x => x.Id.Equals(responseData[1])))
            {
                Logger.Error(
                    LogServiceTypes.Hardware,
                    LogDeviceTypes.VideoWall,
                    Id,
                    $"HandleRouteResponse({data}) - No source with id {responseData[1]}.");
                return;
            }

            cell.SourceId = responseData[0];
            var temp = VideoWallCellSourceChanged;
            temp?.Invoke(this, new GenericDualEventArgs<string, string>(_canvas.Id, cell.Id));
        }
        catch (Exception e)
        {
            Logger.Error(
                LogServiceTypes.Hardware,
                LogDeviceTypes.VideoWall,
                Id,
                $"HandleRouteResponse({data}) - Error: {e.Message}");
        }
    }

    private void SubscribeClient()
    {
        if (_client == null) return;
        _client.ClientConnected += OnConnectCallback;
        _client.StatusChanged += ClientOnStatusChanged;
        _client.ConnectionFailed += ClientOnConnectionFailed;
        _client.RxBytesReceived += DataReceiveHandler;
    }

    private void UnsubscribeClient()
    {
        if (_client == null) return;
        _client.ClientConnected -= OnConnectCallback;
        _client.StatusChanged -= ClientOnStatusChanged;
        _client.ConnectionFailed -= ClientOnConnectionFailed;
        _client.RxBytesReceived -= DataReceiveHandler;
    }

    private void RxTimeout(object? callbackObj)
    {
        _client?.Disconnect();
        UnsubscribeClient();
        _client?.Dispose();
        _client = new Net8TcpClient(_hostname, _port)
        {
            EnableReconnect = true
        };
        SubscribeClient();
        _client.Connect();
    }

    private void Send(byte[] data)
    {
        if (_rxTimer is null || _rxTimer.Disposed)
        {
            _rxTimer = new CTimer(RxTimeout, 5000);
        }
        else
        {
            _rxTimer.Reset(5000);
        }
        _client?.Send(data);
    }
}
