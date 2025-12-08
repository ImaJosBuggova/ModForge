using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client.GUI;

namespace ModForge.Client.Scenes;

public class CreateWorldScene(ModForge modForge) : Scene(modForge)
{
    TextInput worldNameTextInput;
    SelectInput worldGenSelectInput;

    public override void Initialize()
    {
        var vp = modForge.GraphicsDevice.Viewport;

        int width  = vp.Width / 2;      // half screen width

        int x = (vp.Width - width) / 2;   // center horizontally
        int y = (vp.Height - 400) / 2;  // center vertically

        var texture = new Texture2D(modForge.GraphicsDevice, 1, 1);
        texture.SetData([Color.White]);

        AddObject2D(new GUIText(modForge)
        {
            Text = "World name:",
            Bounds = new Rectangle(x, y, width, 50)
        });

        y += 25;

        worldNameTextInput = new TextInput(modForge)
        {
            Bounds = new Rectangle(x, y, width, 50)
        };

        AddObject2D(worldNameTextInput);

        y += 70;

        AddObject2D(new GUIText(modForge)
        {
            Text = "World generation:",
            Bounds = new Rectangle(x, y, width, 50)
        });

        y += 25;

        worldGenSelectInput = new SelectInput(modForge)
        {
            Values = getWorldGenTypes(),
            Bounds = new Rectangle(x, y, width, 50),
            Texture = texture
        };

        AddObject2D(worldGenSelectInput);

        y += 70;

        AddObject2D(new Button(modForge)
        {
            Text = "Configure world generation...",
            Bounds = new Rectangle(x, y, width, 50),
            Texture = texture
        });

        y += 100;

        var backBtn = new Button(modForge)
        {
            Text = "Back",
            Bounds = new Rectangle(x, y, (width / 2) - 10, 50),
            Texture = texture
        };

        //backBtn.OnClick += () => modForge.SetScene(new SingleplayerScene(modForge));

        AddObject2D(backBtn);

        var createBtn = new Button(modForge)
        {
            Text = "Create",
            Bounds = new Rectangle(x + (width / 2) + 10, y, (width / 2) - 10, 50),
            Texture = texture
        };

        createBtn.OnClick += () => 
        {
            var saveDir = Directory.CreateDirectory(Path.Combine(Directory.CreateDirectory("Saves").FullName, worldNameTextInput.Text));
            Type worldGenType = worldGenSelectInput.Values.ElementAt(worldGenSelectInput.SelectedIndex).Value as Type;
            File.WriteAllText(Path.Combine(saveDir.FullName, worldGenType.FullName + ".worldgen"), "");
            //modForge.SetScene(new SingleplayerScene(modForge));
        };

        AddObject2D(createBtn);

        base.Initialize();
    }

    public override void Draw(GameTime gameTime)
    {
        GraphicsDevice.Clear(Color.CornflowerBlue);
        base.Draw(gameTime);
    }

    Dictionary<string, object> getWorldGenTypes()
    {
        Dictionary<string, object> result = [];

        foreach(var type in Assembly.GetExecutingAssembly().GetTypes().Where(t => t.IsClass && !t.IsAbstract && t.IsSubclassOf(typeof(WorldGen.WorldGen)))) result[type.Name] = type;
        
        return result;
    }
}