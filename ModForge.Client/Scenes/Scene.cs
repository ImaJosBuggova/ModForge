using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Runtime.CompilerServices;
using Microsoft.Xna.Framework;
using ModForge.Client;

namespace ModForge.Client.Scenes;

public abstract class Scene(ModForge modForge) : GameObject(modForge)
{
    public new ModForge Game => (ModForge)base.Game;
}