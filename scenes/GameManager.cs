using Godot;
using ArcadeCore.Core;
using SpiderCore;

namespace SpiderBros;

// Autoload: carries the chosen match setup from the menu into the game scene.
public partial class GameManager : Node
{
    public static GameManager Instance { get; private set; } = null!;

    public MatchConfig Config { get; set; } = new();
    public NetRole NetRole { get; set; } = NetRole.None;
    public string JoinAddress { get; set; } = "127.0.0.1";
    public int Port { get; set; } = NetConfig.DefaultPort;

    // Local 2P: which device drives player 2 when only one gamepad (or none) is plugged in.
    public bool Player1UsesPad { get; set; }

    public bool PrologueSeen { get; set; }

    public override void _Ready() => Instance = this;

    public void StartLocal(MatchConfig cfg)
    {
        Config = cfg;
        NetRole = NetRole.None;
        GetTree().ChangeSceneToFile("res://scenes/Game.tscn");
    }

    public void StartHost(MatchConfig cfg)
    {
        cfg.Humans = 2;
        Config = cfg;
        NetRole = NetRole.Host;
        GetTree().ChangeSceneToFile("res://scenes/Game.tscn");
    }

    public void StartJoin(string address)
    {
        JoinAddress = address;
        NetRole = NetRole.Guest;
        GetTree().ChangeSceneToFile("res://scenes/Game.tscn");
    }

    public void BackToMenu()
    {
        NetRole = NetRole.None;
        GetTree().ChangeSceneToFile("res://scenes/Menu.tscn");
    }
}
