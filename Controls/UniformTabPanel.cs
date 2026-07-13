using System.Windows;
using System.Windows.Controls;

namespace Samsun.SGamma.FlowTools.LogElementNode.Controls
{
    public class UniformTabPanel : Panel
    {
        protected override Size MeasureOverride(Size availableSize)
        {
            double maxHeight = 0;

            foreach (UIElement child in Children)
            {
                child.Measure(availableSize);
                maxHeight = Math.Max(maxHeight, child.DesiredSize.Height);
            }

            // Use available width so panel fills the entire tab header area
            return new Size(availableSize.Width, maxHeight);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            if (Children.Count == 0)
                return finalSize;

            double childWidth = finalSize.Width / Children.Count;
            double x = 0;

            foreach (UIElement child in Children)
            {
                child.Arrange(new Rect(x, 0, childWidth, finalSize.Height));
                x += childWidth;
            }

            return finalSize;
        }
    }
}
