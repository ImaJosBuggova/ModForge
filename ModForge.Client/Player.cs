// using System;
// using System.Collections.Generic;
// using System.Linq;
// using Microsoft.Xna.Framework;
// using Microsoft.Xna.Framework.Graphics;
// using Microsoft.Xna.Framework.Input;
// using ModForge.Client.Blocks;
// using ModForge.Client.Scenes;
// using ModForge.Client.World;

// namespace ModForge.Client;

// public abstract class Stat(object value)
// {
//     protected object _value = value;
//     public event EventHandler StatChanged;
//     protected void OnStatChanged() => StatChanged?.Invoke(this, EventArgs.Empty);
// }

// public class Stat<T>(T value) : Stat(value)
// {
//     public  T Value
//     {
//         get => (T)_value;
//         set
//         {
//             _value = value;
//             OnStatChanged();
//         }
//     }
// }

// public class Player(GameScene scene) : Object3D(scene)
// {
//     public readonly Dictionary<string, Stat> Stats = new()
//     {
//         { "Health", new Stat<int>(20) }
//     };

//     public BoundingBox PlayerBounds
//     {
//         get
//         {
//             Vector3 min = Position + new Vector3(-0.3f, 0f, -0.3f);
//             Vector3 max = Position + new Vector3(0.3f, 1.9f, 0.3f);
//             return new BoundingBox(min, max);
//         }
//     }

//     public const float MaxBlockSelectDistance = 5f;
//     public Block SelectedBlock { get; private set; }

//     float _moveSpeed = 5f;
//     float _mouseSensitivity = 0.003f;

//     BoundingBoxRenderer boundingBoxRenderer;
//     BasicEffect boundingBoxEffect;

//     public override void Initialize()
//     {
//         boundingBoxRenderer = new BoundingBoxRenderer(GraphicsDevice);
//         boundingBoxEffect = new BasicEffect(GraphicsDevice)
//         {
//             VertexColorEnabled = true
//         };

//         // TODO: debug
//         Position = new Vector3(0, 1, 0);
//     }

//     public override void Update(GameTime gameTime)
//     {
//         float delta = (float)gameTime.ElapsedGameTime.TotalSeconds;

//         // update player position
//         Vector3 forward = Vector3.Normalize(new Vector3(
//             -(float)Math.Sin(Game.Scene.Camera.Rotation.Y),
//             0,
//             -(float)Math.Cos(Game.Scene.Camera.Rotation.Y)
//         ));

//         Vector3 movement = Vector3.Zero;

//         if(scene.InputManager.IsPressed("MoveForward"))
//             movement += forward;
//         if(scene.InputManager.IsPressed("MoveBackward"))
//             movement -= forward;
//         if(scene.InputManager.IsPressed("MoveLeft"))
//             movement -= Vector3.Normalize(Vector3.Cross(forward, Vector3.Up));
//         if(scene.InputManager.IsPressed("MoveRight"))
//             movement += Vector3.Normalize(Vector3.Cross(forward, Vector3.Up));
//         if(scene.InputManager.IsPressed("Jump"))
//             movement += Vector3.Up;
//         if(scene.InputManager.IsPressed("Crouch"))
//             movement -= Vector3.Up;

//         if (movement != Vector3.Zero)
//         {
//             movement = Vector3.Normalize(movement) * _moveSpeed * delta;
//             moveWithCollision(movement);
//         }

//         // update camera
//         var mouse = Mouse.GetState();
//         var center = new Point(
//             GraphicsDevice.Viewport.Width / 2,
//             GraphicsDevice.Viewport.Height / 2
//         );

//         Game.Scene.Camera.Position = Position + new Vector3(0, 1.8f, 0);
//         Game.Scene.Camera.Rotation = new Quaternion(MathHelper.Clamp(
//             Game.Scene.Camera.Rotation.X - ((mouse.Y - center.Y) * _mouseSensitivity), -MathHelper.PiOver2 + 0.01f, MathHelper.PiOver2 - 0.01f), 
//             Game.Scene.Camera.Rotation.Y - ((mouse.X - center.X) * _mouseSensitivity), 
//             Game.Scene.Camera.Rotation.Z, 
//             Game.Scene.Camera.Rotation.W
//         );

//         // update selected block
//         try
//         {
//             SelectedBlock = null;
        
//             Ray ray = new (Game.Scene.Camera.Position, Game.Scene.Camera.Forward);

//             float closest = MaxBlockSelectDistance;

//             foreach (var block in Game.Scene.OfType<Chunk>().SelectMany(c => c.OfType<Block>()))
//             {
//                 float? hit = ray.Intersects(block.BoundingBox);

//                 if (hit.HasValue && hit.Value < closest)
//                 {
//                     closest = hit.Value;
//                     SelectedBlock = block;
//                 }
//             }
//         }
//         catch(Exception ex)
//         {
//             // Ingored
//         }
//     }

//     public override void Draw(GameTime gameTime)
//     {
//         base.Draw(gameTime);

//         // draw selected block bounds
//         if (SelectedBlock != null)
//         {
//             boundingBoxEffect.World = SelectedBlock.World;
//             boundingBoxEffect.View = Game.Scene.Camera.View;
//             boundingBoxEffect.Projection = Game.Scene.Camera.Projection;
            
//             boundingBoxRenderer.Draw(boundingBoxEffect);
//         }
//     }

//     void moveWithCollision(Vector3 movement)
//     {
//         //Position += movement;
//         //if (scene.OfType<Chunk>().SelectMany(c => c.OfType<Block>()).Any(x => x.BoundingBox.Intersects(PlayerBounds))) Position -= movement;

//         Position += new Vector3(movement.X, 0, 0);
//         foreach(var chunk in scene.OfType<Chunk>().Where(c => c.Octree.Bounds.Intersects(PlayerBounds)))
//         {
//             var blocks = new List<Block>();
//             chunk.Octree.Query(PlayerBounds, blocks);
//             if(blocks.Any(x => x.BoundingBox.Intersects(PlayerBounds)))
//             {
//                 Position -= new Vector3(movement.X, 0, 0);
//                 break;
//             }
//         }

//         Position += new Vector3(0, movement.Y, 0);
//         foreach(var chunk in scene.OfType<Chunk>().Where(c => c.Octree.Bounds.Intersects(PlayerBounds)))
//         {
//             var blocks = new List<Block>();
//             chunk.Octree.Query(PlayerBounds, blocks);
//             if(blocks.Any(x => x.BoundingBox.Intersects(PlayerBounds)))
//             {
//                 Position -= new Vector3(0, movement.Y, 0);
//                 break;
//             }
//         }

//         Position += new Vector3(0, 0, movement.Z);
//         foreach(var chunk in scene.OfType<Chunk>().Where(c => c.Octree.Bounds.Intersects(PlayerBounds)))
//         {
//             var blocks = new List<Block>();
//             chunk.Octree.Query(PlayerBounds, blocks);
//             if(blocks.Any(x => x.BoundingBox.Intersects(PlayerBounds)))
//             {
//                 Position -= new Vector3(0, 0, movement.Z);
//                 break;
//             }
//         }
//     }
// }