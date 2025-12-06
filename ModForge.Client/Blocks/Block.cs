using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModForge.Client.BaseTypes;

namespace ModForge.Client.Blocks;

public abstract class Block(ModForge modForge) : Object3D(modForge)
{
    public BasicEffect Effect;
    // public Matrix World { get; set; } = Matrix.Identity;

    // public Vector3 Position
    // {
    //     get => _position;
    //     set
    //     {
    //         _position = value;
    //         World = Matrix.CreateTranslation(_position);
    //     }
    // }

    //GraphicsDevice _graphicsDevice;
    VertexBuffer _vertexBuffer;
    IndexBuffer _indexBuffer;
    //BasicEffect _effect;
    //Vector3 _position = Vector3.Zero;

    bool surfaceBlock;

    public override void Initialize()
    {
        InitializeCube();
        // _effect = new BasicEffect(GraphicsDevice)
        // {
        //     VertexColorEnabled = true,
        //     LightingEnabled = false
        // };
    }

    private void InitializeCube()
    {
        var vertices = new VertexPositionColor[8];
        float s = 0.5f; // half-size for 1x1x1 cube
        vertices[0] = new VertexPositionColor(new Vector3(-s, -s, -s), Color.Red);
        vertices[1] = new VertexPositionColor(new Vector3(-s, -s, s), Color.Green);
        vertices[2] = new VertexPositionColor(new Vector3(-s, s, -s), Color.Blue);
        vertices[3] = new VertexPositionColor(new Vector3(-s, s, s), Color.Yellow);
        vertices[4] = new VertexPositionColor(new Vector3(s, -s, -s), Color.Cyan);
        vertices[5] = new VertexPositionColor(new Vector3(s, -s, s), Color.Magenta);
        vertices[6] = new VertexPositionColor(new Vector3(s, s, -s), Color.White);
        vertices[7] = new VertexPositionColor(new Vector3(s, s, s), Color.Orange);
        _vertexBuffer = new VertexBuffer(GraphicsDevice,
            typeof(VertexPositionColor),
            8,
            BufferUsage.WriteOnly);
        _vertexBuffer.SetData(vertices);
        var indices = new ushort[]
        {
            // Left
            2,1,0, 2,3,1,
            // Right
            5,6,4, 7,6,5,
            // Bottom
            1,4,0, 5,4,1,
            // Top
            6,3,2, 7,3,6,
            // Back
            4,2,0, 6,2,4,
            // Front
            3,5,1, 7,5,3
        };

        _indexBuffer = new IndexBuffer(GraphicsDevice,
            IndexElementSize.SixteenBits,
            indices.Length,
            BufferUsage.WriteOnly);
        _indexBuffer.SetData(indices);
    }
    
    public void DrawModel(Matrix view, Matrix projection)
    {
        if(Effect == null) return;

        GraphicsDevice.SetVertexBuffer(_vertexBuffer);
        GraphicsDevice.Indices = _indexBuffer;
        Effect.World = World;
        Effect.View = view;
        Effect.Projection = projection;
        foreach (var pass in Effect.CurrentTechnique.Passes)
        {
            pass.Apply();
            GraphicsDevice.DrawIndexedPrimitives(
                PrimitiveType.TriangleList,
                0,
                0,
                _indexBuffer.IndexCount / 3
            );
        }
    }
}