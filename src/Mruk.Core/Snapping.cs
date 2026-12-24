namespace Mruk.Core;

public readonly record struct Box(double X, double Y, double W, double H)
{
    public double Right => X + W;
    public double Bottom => Y + H;
    public double CenterX => X + W / 2;
    public double CenterY => Y + H / 2;
    public bool Contains(double x, double y) => x >= X && x < Right && y >= Y && y < Bottom;
}

public sealed record DesktopWindow(long Id, Box Bounds);

/// <summary>The side of the target window that the robot sits against, from the outside.</summary>
public enum Side { Top, Left, Right, Bottom }

/// <summary><paramref name="Along"/> is the distance from the window's top-left corner along that side.</summary>
public sealed record Attachment(long WindowId, Side Side, double Along);

/// <summary>Pure geometry. Boxes describe the visible robot, not the window it is drawn in.</summary>
public static class Snapping
{
    /// <param name="windows">Front to back.</param>
    public static (double X, double Y, Attachment? Attachment) Snap(
        Box robot, Box area, IReadOnlyList<DesktopWindow> windows, double distance)
    {
        robot = Clamp(robot, area);

        (double Gap, Box Box, Attachment To)? best = null;
        for (var i = 0; i < windows.Count; i++)
        {
            var w = windows[i];
            foreach (var side in Enum.GetValues<Side>())
            {
                var horizontal = side is Side.Top or Side.Bottom;
                var along = horizontal ? robot.X - w.Bounds.X : robot.Y - w.Bounds.Y;
                var to = new Attachment(w.Id, side, along);
                var target = Against(robot, w.Bounds, to);
                var gap = Math.Abs(target.X - robot.X) + Math.Abs(target.Y - robot.Y);
                if (gap > distance || gap >= (best?.Gap ?? double.MaxValue)) continue;
                if (Clamp(target, area) != target) continue;

                // The robot's middle must be next to the edge, and that spot must not be behind another window.
                var (px, py) = side switch
                {
                    Side.Top => (robot.CenterX, w.Bounds.Y + 1),
                    Side.Bottom => (robot.CenterX, w.Bounds.Bottom - 1),
                    Side.Left => (w.Bounds.X + 1, robot.CenterY),
                    _ => (w.Bounds.Right - 1, robot.CenterY),
                };
                if (!w.Bounds.Contains(px, py) || windows.Take(i).Any(front => front.Bounds.Contains(px, py))) continue;
                best = (gap, target, to);
            }
        }

        var (sx, sy) = (Edge(robot.X, area.X, area.Right - robot.W, distance), Edge(robot.Y, area.Y, area.Bottom - robot.H, distance));
        if (best is not { } b) return (sx, sy, null);

        // A closer screen edge wins; otherwise the free axis may still snap to the screen.
        var vertical = b.To.Side is Side.Top or Side.Bottom;
        var screenGap = vertical ? Math.Abs(sy - robot.Y) : Math.Abs(sx - robot.X);
        var snapped = vertical ? sy != robot.Y : sx != robot.X;
        if (snapped && screenGap < b.Gap) return (sx, sy, null);
        return vertical
            ? (sx, b.Box.Y, b.To with { Along = b.To.Along + sx - robot.X })
            : (b.Box.X, sy, b.To with { Along = b.To.Along + sy - robot.Y });
    }

    /// <summary>Where the robot belongs now that its window may have moved or been resized.</summary>
    public static (double X, double Y) Follow(Box robot, Attachment to, Box window, Box area)
    {
        var box = Clamp(Against(robot, window, to), area);
        return (box.X, box.Y);
    }

    /// <summary>
    /// The robot after he has changed his size or shape. His feet and his middle stay where they were, unless he
    /// stood against a side of the screen. Then he stays against it.
    /// </summary>
    public static Box Resize(Box before, double width, double height, Box area)
    {
        // Positions are whole pixels, so he can be a little off.
        const double near = 1.5;
        var x = Math.Abs(before.X - area.X) < near ? area.X
            : Math.Abs(before.Right - area.Right) < near ? area.Right - width
            : before.CenterX - width / 2;
        var y = Math.Abs(before.Y - area.Y) < near ? area.Y : before.Bottom - height;
        return Clamp(new Box(x, y, width, height), area);
    }

    /// <summary>A window at the bottom middle of the screen, or just above the robot when he is in the way.</summary>
    public static Box BottomMiddle(double width, double height, double margin, double gap, Box robot, Box area)
    {
        var box = Clamp(new Box(area.CenterX - width / 2, area.Bottom - margin - height, width, height), area);
        var covered = box.X < robot.Right && robot.X < box.Right && box.Y < robot.Bottom && robot.Y < box.Bottom;
        return covered ? Clamp(box with { Y = robot.Y - gap - height }, area) : box;
    }

    /// <summary>
    /// Four small squares around the robot, two on each side: top left, bottom left, top right, bottom right.
    /// A pair without room on its own side goes to the other one, outside the pair that is there.
    /// </summary>
    public static Box[] Around(Box robot, double size, double gap, double away, Box area)
    {
        double Column(int side, int n) => side < 0 ? robot.X - away - size - n * (size + gap) : robot.Right + away + n * (size + gap);
        var (left, right) = (Column(-1, 0), Column(1, 0));
        if (left < area.X) left = Column(1, 1);
        else if (right + size > area.Right) right = Column(-1, 1);
        var (upper, lower) = (robot.CenterY - gap / 2 - size, robot.CenterY + gap / 2);
        return [.. new[] { (left, upper), (left, lower), (right, upper), (right, lower) }.Select(p => Clamp(new Box(p.Item1, p.Item2, size, size), area))];
    }

    public static Box Clamp(Box box, Box area) => box with
    {
        X = Math.Max(area.X, Math.Min(box.X, area.Right - box.W)),
        Y = Math.Max(area.Y, Math.Min(box.Y, area.Bottom - box.H)),
    };

    private static Box Against(Box robot, Box w, Attachment to)
    {
        // Keep the robot's middle on the side when the window has shrunk.
        var x = Math.Clamp(w.X + to.Along, w.X - robot.W / 2, w.Right - robot.W / 2);
        var y = Math.Clamp(w.Y + to.Along, w.Y - robot.H / 2, w.Bottom - robot.H / 2);
        return to.Side switch
        {
            Side.Top => robot with { X = x, Y = w.Y - robot.H },
            Side.Bottom => robot with { X = x, Y = w.Bottom },
            Side.Left => robot with { X = w.X - robot.W, Y = y },
            _ => robot with { X = w.Right, Y = y },
        };
    }

    private static double Edge(double value, double min, double max, double distance) =>
        value - min <= distance ? min : max - value <= distance ? max : value;
}
