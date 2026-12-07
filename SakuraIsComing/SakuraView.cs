using System.Windows;
using System.Windows.Media;

namespace SakuraIsComing
{
    public sealed class SakuraView : FrameworkElement
    {
        internal SakuraWorld? World { get; set; }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);

            if (World == null) return;
            World.Render(dc);
        }
    }
}