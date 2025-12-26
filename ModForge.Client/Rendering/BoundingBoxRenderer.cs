using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

public class BoundingBoxRenderer(GraphicsDevice device)
{
    static Color selectionColor = Color.Black;

    static readonly VertexPositionColor[] vertices =
    [
        // Bottom square
        new(new(-0.5001f, -0.501f, -0.501f), selectionColor),
        new(new( 0.5001f, -0.501f, -0.501f), selectionColor),

        new(new( 0.5001f, -0.501f, -0.501f), selectionColor),
        new(new( 0.5001f, -0.501f,  0.501f), selectionColor),

        new(new( 0.5001f, -0.501f,  0.501f), selectionColor),
        new(new(-0.5001f, -0.501f,  0.501f), selectionColor),

        new(new(-0.5001f, -0.501f,  0.501f), selectionColor),
        new(new(-0.5001f, -0.501f, -0.501f), selectionColor),

        // Top square
        new(new(-0.501f,  0.501f, -0.501f), selectionColor),
        new(new( 0.501f,  0.501f, -0.501f), selectionColor),

        new(new( 0.501f,  0.501f, -0.501f), selectionColor),
        new(new( 0.501f,  0.501f,  0.501f), selectionColor),

        new(new( 0.501f,  0.501f,  0.501f), selectionColor),
        new(new(-0.501f,  0.501f,  0.501f), selectionColor),

        new(new(-0.501f,  0.501f,  0.501f), selectionColor),
        new(new(-0.501f,  0.501f, -0.501f), selectionColor),

        // Vertical edges
        new(new(-0.501f, -0.501f, -0.501f), selectionColor),
        new(new(-0.501f,  0.501f, -0.501f), selectionColor),

        new(new( 0.501f, -0.501f, -0.501f), selectionColor),
        new(new( 0.501f,  0.501f, -0.501f), selectionColor),

        new(new( 0.501f, -0.501f,  0.501f), selectionColor),
        new(new( 0.501f,  0.501f,  0.501f), selectionColor),

        new(new(-0.501f, -0.501f,  0.501f), selectionColor),
        new(new(-0.501f,  0.501f,  0.501f), selectionColor),
    ];

    public void Draw(Effect effect)
    {
        foreach (var pass in effect.CurrentTechnique.Passes)
        {
            pass.Apply();
            device.DrawUserPrimitives(
                PrimitiveType.LineList,
                vertices,
                0,
                12
            );
        }
    }
}
