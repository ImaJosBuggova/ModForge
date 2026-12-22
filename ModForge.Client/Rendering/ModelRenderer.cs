using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace ModForge.Client.Rendering
{
    public abstract class ModelRenderer(GraphicsDevice device) : System.IDisposable
    {
        protected GraphicsDevice GraphicsDevice = device;

        protected VertexBuffer VertexBuffer;
        protected IndexBuffer IndexBuffer;

        public virtual void Draw(Effect effect)
        {
            if (VertexBuffer == null || IndexBuffer == null || effect == null) return;

            //GraphicsDevice.DepthStencilState = DepthStencilState.Default;

            GraphicsDevice.SetVertexBuffer(VertexBuffer);
            GraphicsDevice.Indices = IndexBuffer;

            foreach (var pass in effect.CurrentTechnique.Passes)
            {
                pass.Apply();
                GraphicsDevice.DrawIndexedPrimitives(
                    PrimitiveType.TriangleList,
                    0,
                    0,
                    IndexBuffer.IndexCount / 3
                );
            }

        }

        public void DrawRange(Effect effect, int startIndex, int triangleCount)
        {
            if (VertexBuffer == null || IndexBuffer == null || effect == null) return;
            GraphicsDevice.SetVertexBuffer(VertexBuffer);
            GraphicsDevice.Indices = IndexBuffer;
            foreach (var pass in effect.CurrentTechnique.Passes)
            {
                pass.Apply();
                GraphicsDevice.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, startIndex, triangleCount);
            }
        }

        public void Dispose()
        {
            VertexBuffer?.Dispose();
            IndexBuffer?.Dispose();
        }
    }
}
