using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace ModForge.Client.Rendering
{
    public class BlockModelRenderer : ModelRenderer
    {
        public BlockModelRenderer(GraphicsDevice device) : base(device)
        {
            var v = new VertexPositionTexture[]
            {
                // FRONT (+Z)
                new(new Vector3(-0.5f, -0.5f,  0.5f), new Vector2(0, 1)), // 0
                new(new Vector3( 0.5f, -0.5f,  0.5f), new Vector2(1, 1)), // 1
                new(new Vector3( 0.5f,  0.5f,  0.5f), new Vector2(1, 0)), // 2
                new(new Vector3(-0.5f,  0.5f,  0.5f), new Vector2(0, 0)), // 3

                // BACK (-Z)
                new(new Vector3(-0.5f, -0.5f, -0.5f), new Vector2(1, 1)), // 4 (flipped)
                new(new Vector3( 0.5f, -0.5f, -0.5f), new Vector2(0, 1)), // 5
                new(new Vector3( 0.5f,  0.5f, -0.5f), new Vector2(0, 0)), // 6
                new(new Vector3(-0.5f,  0.5f, -0.5f), new Vector2(1, 0)), // 7

                // TOP (+Y)
                new(new Vector3(-0.5f,  0.5f,  0.5f), new Vector2(0, 1)), // 8
                new(new Vector3( 0.5f,  0.5f,  0.5f), new Vector2(1, 1)), // 9
                new(new Vector3( 0.5f,  0.5f, -0.5f), new Vector2(1, 0)), // 10
                new(new Vector3(-0.5f,  0.5f, -0.5f), new Vector2(0, 0)), // 11

                // BOTTOM (-Y)
                new(new Vector3(-0.5f, -0.5f,  0.5f), new Vector2(0, 0)), // 12
                new(new Vector3( 0.5f, -0.5f,  0.5f), new Vector2(1, 0)), // 13
                new(new Vector3( 0.5f, -0.5f, -0.5f), new Vector2(1, 1)), // 14
                new(new Vector3(-0.5f, -0.5f, -0.5f), new Vector2(0, 1)), // 15

                // LEFT (-X)
                new(new Vector3(-0.5f, -0.5f,  0.5f), new Vector2(1, 1)), // 16
                new(new Vector3(-0.5f,  0.5f,  0.5f), new Vector2(1, 0)), // 17
                new(new Vector3(-0.5f,  0.5f, -0.5f), new Vector2(0, 0)), // 18
                new(new Vector3(-0.5f, -0.5f, -0.5f), new Vector2(0, 1)), // 19

                // RIGHT (+X)
                new(new Vector3( 0.5f, -0.5f,  0.5f), new Vector2(0, 1)), // 20
                new(new Vector3( 0.5f,  0.5f,  0.5f), new Vector2(0, 0)), // 21
                new(new Vector3( 0.5f,  0.5f, -0.5f), new Vector2(1, 0)), // 22
                new(new Vector3( 0.5f, -0.5f, -0.5f), new Vector2(1, 1)), // 23
            };

            ushort[] i =
            {
                // FRONT
                2, 1, 0, 
                3, 2, 0,

                // BACK
                4, 5, 6, 
                4, 6, 7,
                
                // LEFT
                18, 17, 16, 
                19, 18, 16,

                // RIGHT
                20, 21, 22, 
                20, 22, 23,

                // TOP
                10, 9, 8, 
                11, 10, 8,

                // BOTTOM
                12, 13, 14, 
                12, 14, 15
            };


            VertexBuffer = new VertexBuffer(GraphicsDevice, typeof(VertexPositionTexture), v.Length, BufferUsage.WriteOnly);
            VertexBuffer.SetData(v);

            IndexBuffer = new IndexBuffer(GraphicsDevice, IndexElementSize.SixteenBits, i.Length, BufferUsage.WriteOnly);
            IndexBuffer.SetData(i);
        }
    }
}
