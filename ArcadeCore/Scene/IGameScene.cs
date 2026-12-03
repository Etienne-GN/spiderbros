using ArcadeCore.Core;

namespace SpiderBros;

public interface IGameScene
{
    string GameId { get; }
    int LocalPlayerIndex { get; set; }
    byte[] SerializeLocalInput();
    byte[] StepSim(PlayerInput p0, PlayerInput p1, uint tick);
}
