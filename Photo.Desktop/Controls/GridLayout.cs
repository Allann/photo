using Avalonia;

namespace Photo.Desktop.Controls;

/// <summary>Grid styles (settings.grid.style).</summary>
public enum GridStyle { Card = 0, Tile = 1, Justified = 2, Masonry = 3 }

/// <summary>Box-layout algorithms ported from layout.ts.</summary>
public static class GridLayout
{
    /// <summary>
    /// Justified rows: greedily fill rows at <paramref name="targetHeight"/>, then scale each full row to
    /// the container width, choosing the break that keeps the row height closest to the target.
    /// </summary>
    public static double Justified(IReadOnlyList<double> aspects, int start, int count, double containerWidth,
        double targetHeight, double spacing, Rect[] boxes, int[] boxIndex, double originY)
    {
        double y = originY;
        var row = new List<int>();
        double rowWidth = 0;

        void ProcessRow(List<int> items, bool isLast)
        {
            if (items.Count == 0) return;
            double totalAspect = 0;
            foreach (var i in items) totalAspect += aspects[i];
            double available = containerWidth - (items.Count - 1) * spacing;
            double rowHeight = isLast ? targetHeight : available / totalAspect;
            if (isLast && totalAspect * targetHeight > available) rowHeight = available / totalAspect;
            double x = 0;
            foreach (var i in items)
            {
                double w = rowHeight * aspects[i];
                boxes[boxIndex[i]] = new Rect(x, y, w, rowHeight);
                x += w + spacing;
            }
            y += rowHeight + spacing;
        }

        for (int k = start; k < start + count; k++)
        {
            double aspect = aspects[k];
            double scaled = aspect * targetHeight;
            double cost = row.Count > 0 ? spacing : 0;
            if (rowWidth + cost + scaled > containerWidth && row.Count > 0)
            {
                double prevAspect = 0;
                foreach (var i in row) prevAspect += aspects[i];
                double heightBefore = (containerWidth - Math.Max(0, row.Count - 1) * spacing) / prevAspect;
                double heightAfter = (containerWidth - row.Count * spacing) / (prevAspect + aspect);
                if (Math.Abs(heightBefore - targetHeight) < Math.Abs(heightAfter - targetHeight))
                {
                    ProcessRow(row, false);
                    row = [k];
                    rowWidth = scaled;
                }
                else
                {
                    row.Add(k);
                    ProcessRow(row, false);
                    row = [];
                    rowWidth = 0;
                }
            }
            else
            {
                row.Add(k);
                rowWidth += scaled + cost;
            }
        }
        ProcessRow(row, true);
        return y > originY ? y - spacing : originY;
    }

    /// <summary>Masonry: fixed-width columns, each item goes to the currently shortest column.</summary>
    public static double Masonry(IReadOnlyList<double> aspects, int start, int count, double containerWidth,
        double targetWidth, double spacing, Rect[] boxes, int[] boxIndex, double originY)
    {
        int columns = Math.Max(1, (int)Math.Floor(containerWidth / targetWidth));
        double columnWidth = (containerWidth - (columns - 1) * spacing) / columns;
        var heights = new double[columns];
        for (int k = start; k < start + count; k++)
        {
            double h = columnWidth / aspects[k];
            int shortest = 0;
            for (int c = 1; c < columns; c++) if (heights[c] < heights[shortest]) shortest = c;
            boxes[boxIndex[k]] = new Rect(shortest * (columnWidth + spacing), originY + heights[shortest], columnWidth, h);
            heights[shortest] += h + spacing;
        }
        return count > 0 ? originY + heights.Max() - spacing : originY;
    }
}
