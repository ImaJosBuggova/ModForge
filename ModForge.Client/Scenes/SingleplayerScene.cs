// using System;
// using System.IO;
// using Microsoft.Xna.Framework;
// using Microsoft.Xna.Framework.Graphics;
// using ModForge.Client.GUI;

// namespace ModForge.Client.Scenes;

// public class SingleplayerScene(ModForge modForge) : Scene(modForge)
// {
//     public override void Initialize()
//     {
//         var vp = modForge.GraphicsDevice.Viewport;

//         int width  = vp.Width / 2;      // half screen width

//         int x = (vp.Width - width) / 2;   // center horizontally
//         int y = (vp.Height + 100) / 2;  // center vertically

//         var texture = new Texture2D(modForge.GraphicsDevice, 1, 1);
//         texture.SetData([Color.White]);

//         var saves = Directory.CreateDirectory("Saves").GetDirectories();

//         foreach (var save in saves)
//         {
//             AddObject2D(new GUIText(modForge)
//             {
//                 Text = save.Name,
//                 Bounds = new Rectangle(x, y + 10, width - 50, 50)
//             });

//             var playBtn = new Button(modForge)
//             {
//                 Text = ">",
//                 Bounds = new Rectangle(x + width - 50, y, 50, 50),
//                 Texture = texture
//             };

//             playBtn.OnClick += () => 
//             {
//                 var worldTypeName = Path.GetFileNameWithoutExtension(Directory.GetFiles(save.FullName, "*.worldgen")[0]);
                
//                 modForge.SetScene((Scene)Activator.CreateInstance(
//                     typeof(GameScene<>).MakeGenericType(Type.GetType(worldTypeName)), modForge
//                 ));
//             };

//             AddObject2D(playBtn);

//             y += 60;
//         }

//         if (saves.Length == 0)
//         {
//             AddObject2D(new GUIText(modForge)
//             {
//                 Text = "No save games found.",
//                 Bounds = new Rectangle(x, y, width, 50)
//             });

//             y += 25;
//         }

//         var createWorldBtn = new Button(modForge)
//         {
//             Text = "Create World",
//             Bounds = new Rectangle(x, y, width, 50),
//             Texture = texture
//         };
//         createWorldBtn.OnClick += () => modForge.SetScene(new CreateWorldScene(modForge));
//         AddObject2D(createWorldBtn);

//         y += 75;

//         var cancelBtn = new Button(modForge)
//         {
//             Text = "Back",
//             Bounds = new Rectangle(x, y, width, 50),
//             Texture = texture
//         };
//         cancelBtn.OnClick += () => modForge.SetScene(new MenuScene(modForge));
//         AddObject2D(cancelBtn);

//         base.Initialize();
//     }

//     public override void Draw(GameTime gameTime)
//     {
//         GraphicsDevice.Clear(Color.CornflowerBlue);
//         base.Draw(gameTime);
//     }
// }