using System.Linq;
using Uwp.Backend.SilkGL.Gui;
using UnityEngine;
using Xunit;

namespace Uwp.Backend.SilkGL.Tests
{
    public class GuiFramePassTests
    {
        [Fact]
        public void DepthOrderIsAscendingAndStable()
        {
            var items = new[] { ("a", 2f), ("b", 0f), ("c", 2f), ("d", -1f) };
            var ordered = GuiFramePass.OrderByDepth(items, i => i.Item2).Select(i => i.Item1).ToArray();
            Assert.Equal(new[] { "d", "b", "a", "c" }, ordered);
        }

        [Fact]
        public void BottomLeftScreenRectBecomesTopLeftImguiRect()
        {
            // Screen height 100: a rect with bottom y = 10 and height 20 spans 10..30 from the bottom,
            // i.e. 70..90 from the top.
            Rect r = GuiFramePass.ToTopLeftOrigin(new Rect(5f, 10f, 40f, 20f), 100f);
            Assert.Equal(5f, r.x);
            Assert.Equal(70f, r.y);
            Assert.Equal(40f, r.width);
            Assert.Equal(20f, r.height);
        }
    }
}
