using Uwp.Backend.SilkGL.Gui;
using UnityEngine;
using Xunit;

namespace Uwp.Backend.SilkGL.Tests
{
    public class GuiBatchTests
    {
        private static readonly Color White = new Color(1f, 1f, 1f, 1f);

        private static float[] Vertex(float[] all, int index)
        {
            float[] v = new float[GuiBatch.FloatsPerVertex];
            System.Array.Copy(all, index * GuiBatch.FloatsPerVertex, v, 0, v.Length);
            return v;
        }

        [Fact]
        public void SingleQuadEmitsSixVerticesWithTopEdgeUvs()
        {
            GuiBatch b = new GuiBatch();
            b.AddQuad(new PixelRect(10, 20, 30, 40), GuiUv.Full, White, 7);

            Assert.Equal(6, b.VertexCount);
            Assert.Single(b.Commands);
            Assert.Equal(7u, b.Commands[0].Texture);
            Assert.Equal(0, b.Commands[0].FirstVertex);
            Assert.Equal(6, b.Commands[0].VertexCount);
            Assert.Null(b.Commands[0].Clip);

            float[] all = b.ToVertexArray();
            Assert.Equal(6 * GuiBatch.FloatsPerVertex, all.Length);

            // Top-left vertex: position (10, 20), uv (0, 1) because GuiUv.Full samples the top row at v = 1.
            float[] tl = Vertex(all, 0);
            Assert.Equal(new[] { 10f, 20f, 0f, 1f, 1f, 1f, 1f, 1f }, tl);

            // Bottom-right vertex of the second triangle: position (40, 60), uv (1, 0).
            float[] br = Vertex(all, 4);
            Assert.Equal(new[] { 40f, 60f, 1f, 0f, 1f, 1f, 1f, 1f }, br);
        }

        [Fact]
        public void TintIsWrittenToEveryVertex()
        {
            GuiBatch b = new GuiBatch();
            b.AddQuad(new PixelRect(0, 0, 1, 1), GuiUv.Full, new Color(0.25f, 0.5f, 0.75f, 0.5f), 1);
            float[] all = b.ToVertexArray();
            for (int i = 0; i < 6; i++)
                Assert.Equal(new[] { 0.25f, 0.5f, 0.75f, 0.5f }, System.Array.ConvertAll(new[] {
                    all[i * 8 + 4], all[i * 8 + 5], all[i * 8 + 6], all[i * 8 + 7] }, x => x));
        }

        [Fact]
        public void ConsecutiveQuadsWithSameTextureAndClipMerge()
        {
            GuiBatch b = new GuiBatch();
            for (int i = 0; i < 5; i++)
                b.AddQuad(new PixelRect(i, 0, 1, 1), GuiUv.Full, White, 3);

            Assert.Equal(30, b.VertexCount);
            Assert.Single(b.Commands);
            Assert.Equal(30, b.Commands[0].VertexCount);
        }

        [Fact]
        public void TextureChangeSplitsCommands()
        {
            GuiBatch b = new GuiBatch();
            b.AddQuad(new PixelRect(0, 0, 1, 1), GuiUv.Full, White, 3);
            b.AddQuad(new PixelRect(0, 0, 1, 1), GuiUv.Full, White, 3);
            b.AddQuad(new PixelRect(0, 0, 1, 1), GuiUv.Full, White, 9);
            b.AddQuad(new PixelRect(0, 0, 1, 1), GuiUv.Full, White, 3);

            Assert.Equal(3, b.Commands.Count);
            Assert.Equal(new uint[] { 3, 9, 3 }, new[] { b.Commands[0].Texture, b.Commands[1].Texture, b.Commands[2].Texture });
            Assert.Equal(12, b.Commands[0].VertexCount);
            Assert.Equal(12, b.Commands[1].FirstVertex);
        }

        [Fact]
        public void ClipChangeSplitsCommandsAndIsRecorded()
        {
            GuiBatch b = new GuiBatch();
            b.AddQuad(new PixelRect(0, 0, 1, 1), GuiUv.Full, White, 3);
            b.Clip = new PixelRect(5, 5, 50, 50);
            b.AddQuad(new PixelRect(0, 0, 1, 1), GuiUv.Full, White, 3);
            b.AddQuad(new PixelRect(0, 0, 1, 1), GuiUv.Full, White, 3);
            b.Clip = null;
            b.AddQuad(new PixelRect(0, 0, 1, 1), GuiUv.Full, White, 3);

            Assert.Equal(3, b.Commands.Count);
            Assert.Null(b.Commands[0].Clip);
            Assert.Equal(new PixelRect(5, 5, 50, 50), b.Commands[1].Clip);
            Assert.Equal(12, b.Commands[1].VertexCount);
            Assert.Null(b.Commands[2].Clip);
        }

        [Fact]
        public void EmptyRectanglesAreDropped()
        {
            GuiBatch b = new GuiBatch();
            b.AddQuad(new PixelRect(0, 0, 0, 10), GuiUv.Full, White, 1);
            b.AddQuad(new PixelRect(0, 0, 10, -1), GuiUv.Full, White, 1);
            Assert.Equal(0, b.VertexCount);
            Assert.Empty(b.Commands);
        }

        [Fact]
        public void ClearResetsBatchAndClip()
        {
            GuiBatch b = new GuiBatch();
            b.Clip = new PixelRect(0, 0, 4, 4);
            b.AddQuad(new PixelRect(0, 0, 1, 1), GuiUv.Full, White, 1);
            b.Clear();
            Assert.Equal(0, b.VertexCount);
            Assert.Empty(b.Commands);
            Assert.Null(b.Clip);
        }
    }
}
