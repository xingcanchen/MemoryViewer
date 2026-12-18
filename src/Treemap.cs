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

        protected override Size MeasureOverride(Size available)
        {
            double w = double.IsInfinity(available.Width) ? 600 : available.Width;
            double h = double.IsInfinity(available.Height) ? 240 : available.Height;
            foreach (UIElement c in InternalChildren) c.Measure(new Size(w, h));
            return new Size(w, h);
        }

        protected override Size ArrangeOverride(Size final)
        {
            var children = InternalChildren.Cast<UIElement>().ToList();
            var items = children.Select(c => new { c, w = WeightOf(c) }).Where(x => x.w > 0).OrderByDescending(x => x.w).ToList();
            foreach (var c in children.Where(c => WeightOf(c) <= 0)) c.Arrange(new Rect(0, 0, 0, 0));
            double total = items.Sum(x => x.w);
            if (total <= 0 || final.Width <= 0 || final.Height <= 0) return final;
            double area = final.Width * final.Height;
            var rects = Squarify(items.Select(x => x.w / total * area).ToList(), new Rect(0, 0, final.Width, final.Height));
            double g = Gap / 2;
            for (int i = 0; i < items.Count; i++)
            {
                var r = rects[i];
                var inner = new Rect(r.X + g, r.Y + g, Math.Max(0, r.Width - Gap), Math.Max(0, r.Height - Gap));
                items[i].c.Measure(inner.Size);
                items[i].c.Arrange(inner);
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
