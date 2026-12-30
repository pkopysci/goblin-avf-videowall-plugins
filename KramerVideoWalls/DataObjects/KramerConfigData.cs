using GoblinDomain.Data.RoutingData;

namespace KramerVideoWalls.DataObjects;


internal class KramerConfigData
{
    public List<Source> Sources { get; init; } = [];
    public List<KramerVideoWallCanvas> Canvases { get; init; } = [];
}