using Godot;

namespace SpiderBros;

public static class SceneRouter
{
    public static void ChangeTo(SceneTree tree, string scenePath) => tree.ChangeSceneToFile(scenePath);
}
