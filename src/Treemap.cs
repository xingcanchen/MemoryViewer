using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace MemoryViewer
{
    /// <summary>内存地图里的一个方块。</summary>
    public sealed class TileVM
    {
        public string Name { get; set; }
        public string MemText { get; set; }
        public string Tooltip { get; set; }
        public double Weight { get; set; }
        public Brush Fill { get; set; }
        public Brush Fg { get; set; }
        public ICommand Command { get; set; }
        public bool Clickable { get; set; }
    }

    /// <summary>按占用大小切方块的面板：每个子元素的面积和它的 Weight 成正比，尽量切得接近正方形。</summary>
    public sealed class TreemapPanel : Panel
    {
        public double Gap { get; set; }

        public TreemapPanel() { Gap = 3; }

        static double WeightOf(UIElement c)
        {
            var fe = c as FrameworkElement;
            var t = fe != null ? fe.DataContext as TileVM : null;
            return t != null ? Math.Max(0, t.Weight) : 0;
        }

        // 每个子元素的位置只在“量尺寸”这一步算一次；摆放时直接用，不再重新量，否则会反复触发重新排版
        readonly Dictionary<UIElement, Rect> layout = new Dictionary<UIElement, Rect>();
        Size layoutSize;

        void Compute(Size size)
        {
            layout.Clear();
            layoutSize = size;
            var children = InternalChildren.Cast<UIElement>().ToList();
            var items = children.Select(c => new { c, w = WeightOf(c) }).Where(x => x.w > 0).OrderByDescending(x => x.w).ToList();
            foreach (var c in children) layout[c] = new Rect(0, 0, 0, 0);
            double total = items.Sum(x => x.w);
            if (total <= 0 || size.Width <= 0 || size.Height <= 0) return;
            double area = size.Width * size.Height;
            var rects = Squarify(items.Select(x => x.w / total * area).ToList(), new Rect(0, 0, size.Width, size.Height));
            double g = Gap / 2;
            for (int i = 0; i < items.Count; i++)
            {
                var r = rects[i];
                layout[items[i].c] = new Rect(r.X + g, r.Y + g, Math.Max(0, r.Width - Gap), Math.Max(0, r.Height - Gap));
            }
        }

        protected override Size MeasureOverride(Size available)
        {
            double w = double.IsInfinity(available.Width) ? 600 : available.Width;
            double h = double.IsInfinity(available.Height) ? 240 : available.Height;
            Compute(new Size(w, h));
            foreach (UIElement c in InternalChildren)
            {
                Rect r;
                c.Measure(layout.TryGetValue(c, out r) ? r.Size : new Size(0, 0));
            }
            return new Size(w, h);
        }

        protected override Size ArrangeOverride(Size final)
        {
            if (final != layoutSize) Compute(final);
            foreach (UIElement c in InternalChildren)
            {
                Rect r;
                c.Arrange(layout.TryGetValue(c, out r) ? r : new Rect(0, 0, 0, 0));
            }
            return final;
        }
        static double Worst(List<double> row, double side)
        {
            double s = row.Sum(), max = row.Max(), min = row.Min();
            if (s <= 0 || min <= 0) return double.MaxValue;
            return Math.Max(side * side * max / (s * s), s * s / (side * side * min));
        }

        static List<Rect> Squarify(List<double> areas, Rect r)
        {
            var result = new List<Rect>();
            int i = 0;
            while (i < areas.Count)
            {
                double side = Math.Min(r.Width, r.Height);
                var row = new List<double> { areas[i] };
                int j = i + 1;
                while (j < areas.Count)
                {
                    var next = new List<double>(row) { areas[j] };
                    if (Worst(next, side) <= Worst(row, side)) { row = next; j++; } else break;
                }
                double rowArea = row.Sum();
                if (r.Width >= r.Height)
                {
                    double colW = r.Height > 0 ? rowArea / r.Height : 0;
                    double y = r.Y;
                    foreach (var a in row) { double h = colW > 0 ? a / colW : 0; result.Add(new Rect(r.X, y, colW, h)); y += h; }
                    r = new Rect(r.X + colW, r.Y, Math.Max(0, r.Width - colW), r.Height);
                }
                else
                {
                    double rowH = r.Width > 0 ? rowArea / r.Width : 0;
                    double x = r.X;
                    foreach (var a in row) { double w = rowH > 0 ? a / rowH : 0; result.Add(new Rect(x, r.Y, w, rowH)); x += w; }
                    r = new Rect(r.X, r.Y + rowH, r.Width, Math.Max(0, r.Height - rowH));
                }
                i = j;
            }
            return result;
        }
    }
}
