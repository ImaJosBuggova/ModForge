using System;
using Microsoft.Xna.Framework;

namespace ModForge.Client.Scenes;

public abstract class Scene(ModForge modForge) : GameObject(modForge)
{
    public new ModForge Game => (ModForge)base.Game;
}