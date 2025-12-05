namespace ModForge.Client.Scenes;

public class GameScene<T>(ModForge modForge) : Scene(modForge) where T : WorldGen.WorldGen, new ()
{
    public T WorldGen { get; private set; } = new T();

    public Player Player { get; private set; } = new Player(modForge);

    public Camera Camera { get; private set; } = new Camera(modForge);
}