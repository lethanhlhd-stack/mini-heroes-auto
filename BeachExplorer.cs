using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Threading;

internal static class BeachExplorer
{
    internal const string Action = "beach";
    internal const int DefaultTileLimit = 30;
    private static readonly Point Entrance = new Point(276, 805);
    private static readonly Point BeachDestination = new Point(361, 170);
    private static readonly Point BlueCard = new Point(350, 900);
    private static readonly Point RedCard = new Point(269, 900);
    private static readonly Point ExplorationAssistant = new Point(473, 918);
    private static readonly Point CaveReturn = new Point(270, 603);
    private static readonly Point[] Cells = BoardCells();
    private static readonly Point[] CaveCells = BuildCaveCells();

    private static Point[] BuildCaveCells()
    {
        var cells = new List<Point>();
        for (int row = 0; row <= 6; row++)
        {
            int depth = Math.Min(row, 6 - row);
            for (int column = 0; column < 4 + depth; column++)
            {
                int x = 143 - 42 * depth + column * 85;
                if (x >= 46 && x <= 494) cells.Add(new Point(x, 294 + row * 63));
            }
        }
        return cells.ToArray();
    }
    private static readonly Point[] SurfaceSamples = {
        new Point(-21, -11), new Point(21, -11), new Point(-21, 11), new Point(21, 11),
        new Point(-15, -21), new Point(15, -21), new Point(0, 23)
    };

    private enum Board { None, Beach, Snow, Desert, MusicCity, AncientTemple, Cleared }
    private enum QuestKind { Hat, Bandits }

    private sealed class RuinsQuest
    {
        internal readonly QuestKind Kind;
        internal readonly int Floor;

        internal RuinsQuest(QuestKind kind, int floor)
        {
            Kind = kind;
            Floor = floor;
        }

        internal string Description { get { return Kind == QuestKind.Hat ? "tìm Mũ Ma Thuật" : "đánh nhóm cướp"; } }
    }
    internal enum Marker { Empty, Loot, Wood, Gate, Chest, Unknown, Enemy, Portal, Stamina }

    // The snow exit is drawn as a faint outlined arch and up arrow on a covered tile.
    private static readonly string[] SnowExitOutline = {
        ".........................",
        ".........................",
        ".........................",
        ".......###########.......",
        ".....#............##.....",
        "....#..#............#....",
        "...##............#.......",
        "...#....#########........",
        "..#....#..##.##..#....#..",
        ".##...##..#...##.##...##.",
        ".#...##.##.....#####.#.#.",
        ".#...#.##.......####...#.",
        ".....###.........###...#.",
        ".....##.##......##.#...#.",
        ".....#...#......#..#...#.",
        "..#..#...#......#..#..##.",
        ".....#...#......#..##..#.",
        ".....#.###......#..#...#.",
        ".#...###############...#.",
        "#.......................#",
        "#.......................#",
        "#.......................#",
        ".#######################."
    };

    private static readonly string[] GrassExitOutline = {
        ".........................", ".........................", ".........................",
        ".........................", ".....##...........##.....", ".................#.#.....",
        "....#..#.........#..#....", "...#....#...#...#....#...", "..#....###########....#..",
        ".#....#####...####....#..", ".#.#..####.....####..#.#.", ".#...####.......####...#.",
        ".#...###.........###...#.", ".#...#####.....#####...#.", ".#...#####.....#####...#.",
        ".##..#####.....#####..##.", ".#.#######.....######..#.", ".#...#####.....#####...#.",
        ".#...###############...#.", "##...###############...##", "#.......................#",
        "#.......................#", "#########################"
    };

    private static readonly string[] FinalChestOutline = {
        ".........................", ".........................", ".........................",
        ".........................", "..####....#..#....####...", ".#...#...#....#...#...#..",
        "#...#..............#.....", "#......................#.", ".........................",
        ".........................", "#......................#.", "#..................#...#.",
        "#...#....#....#....#...#.", ".########......########..", "#......................#.",
        "#......................#.", ".......#........#........", ".##..................##..",
        "..........####...........", "......#..................", ".....................#...",
        "..####################...", "........................."
    };

    private static Point[] BoardCells()
    {
        var cells = new List<Point>();
        for (int row = 0; row < 11; row++)
        {
            int y = (int)Math.Round(170 + row * 63.5);
            for (int x = row % 2 == 0 ? 106 : 63; x <= 510; x += 85)
                cells.Add(new Point(x, y));
        }
        return cells.ToArray();
    }

    private static Color Pixel(Bitmap screen, Point point)
    {
        Point actual = ToScreen(screen, point);
        return screen.GetPixel(actual.X, actual.Y);
    }

    private static Point ToScreen(Bitmap screen, Point point)
    {
        return new Point(point.X * screen.Width / 540, point.Y * screen.Height / 960);
    }

    private static bool Openable(Bitmap screen, Point tile, Board board)
    {
        return HasSurface(screen, tile, board, true) && !IsBlocked(screen, tile);
    }

    private static bool IsRevealedTile(Bitmap screen, Point tile)
    {
        // All supported maps use the same charcoal ground for tiles already explored.
        return SurfaceSamples.Count(offset => {
            Color c = Pixel(screen, Point.Add(tile, (Size)offset));
            return c.R >= 32 && c.R <= 45 && c.G >= 35 && c.G <= 47 &&
                c.B >= 30 && c.B <= 47 && Math.Abs(c.R - c.B) <= 8;
        }) >= 4;
    }

    private static bool HasSurface(Bitmap screen, Point tile, Board board, bool openable)
    {
        if (board == Board.Cleared) return false;
        return SurfaceSamples.Count(offset => {
            Color c = Pixel(screen, Point.Add(tile, (Size)offset));
            if (board == Board.AncientTemple)
                return openable
                    ? c.R >= 48 && c.R <= 85 && c.G >= 103 && c.G <= 136 && c.B >= 92 && c.B <= 123 &&
                        c.G >= c.R + 33 && c.B >= c.R + 25 && c.G >= c.B + 5 && c.G <= c.B + 24
                    : c.R >= 15 && c.R <= 34 && c.G >= 39 && c.G <= 60 && c.B >= 32 && c.B <= 52 &&
                        c.G >= c.R + 13 && c.G >= c.B + 3 && c.G <= c.B + 15;
            if (board == Board.MusicCity)
                return openable
                    ? c.R >= 68 && c.R <= 116 && c.G >= 60 && c.G <= 105 && c.B >= 91 && c.B <= 140 &&
                        c.R >= c.G + 3 && c.B >= c.G + 19
                    : c.R >= 23 && c.R <= 47 && c.G >= 20 && c.G <= 34 && c.B <= 60 &&
                        c.G <= c.R + 2 && c.B >= c.G + 7;
            if (board == Board.Snow)
                return openable
                    ? c.B >= 130 && c.G >= 85 && c.B >= c.G + 29 && c.G >= c.R + 29
                    : c.B >= 47 && c.B <= 112 && c.G >= 28 && c.G <= 75 &&
                        c.B >= c.G + 12 && c.G >= c.R + 9;
            if (board == Board.Desert)
                return openable
                    ? c.R >= 175 && c.G >= 120 && c.R >= c.G + 24 && c.G >= c.B + 31
                    : c.R >= 65 && c.R <= 111 && c.G >= 47 && c.G <= 84 &&
                        c.R >= c.G + 9 && c.G >= c.B + 12;
            return openable
                ? c.G >= 133 && c.G >= c.R + 32 && c.G >= c.B + 30
                : c.G >= 42 && c.G <= 115 && c.G >= c.R + 12 && c.G >= c.B + 12;
        }) >= 5;
    }

    internal static bool LooksLikeBoard(Bitmap screen) { return IdentifyBoard(screen) != Board.None; }

    private static Board IdentifyBoard(Bitmap screen)
    {
        if (screen.Width < 540 || Math.Abs(screen.Width * 960L - screen.Height * 540L) > screen.Width * 8L)
            return Board.None;
        int blue = 0, yellow = 0;
        for (int x = Entrance.X - 15; x <= Entrance.X + 15; x += 2)
        for (int y = Entrance.Y - 22; y <= Entrance.Y + 18; y += 2)
        {
            Color c = Pixel(screen, new Point(x, y));
            if (c.B >= 140 && c.B >= c.R + 48 && c.G >= c.R + 32) blue++;
            if (c.R > 175 && c.G >= 120 && c.G > c.B + 55) yellow++;
        }
        if (blue < 12 && yellow < 16) return Board.None;
        int beach = CountCoveredTiles(screen, Board.Beach);
        if (beach >= 4) return Board.Beach;
        int snow = CountCoveredTiles(screen, Board.Snow);
        if (snow >= 4) return Board.Snow;
        int desert = CountCoveredTiles(screen, Board.Desert);
        if (desert >= 8) return Board.Desert;
        int music = CountCoveredTiles(screen, Board.MusicCity);
        if (music >= 8) return Board.MusicCity;
        int temple = CountCoveredTiles(screen, Board.AncientTemple);
        if (temple >= 6) return Board.AncientTemple;

        // Late in a floor, nearly all tiles may have been explored.
        if (Cells.Count(tile => IsRevealedTile(screen, tile)) >= 12)
        {
            if (temple > Math.Max(music, Math.Max(desert, Math.Max(snow, beach)))) return Board.AncientTemple;
            if (music > Math.Max(desert, Math.Max(snow, beach))) return Board.MusicCity;
            if (desert > snow && desert > beach) return Board.Desert;
            if (snow > beach && snow > desert) return Board.Snow;
            if (beach > 0) return Board.Beach;
            if (FindVisibleGoal(screen, 2).HasValue || FindVisibleGoal(screen, 3).HasValue)
                return Board.Cleared;
        }
        return Board.None;
    }

    private static int CountCoveredTiles(Bitmap screen, Board board)
    {
        return Cells.Count(tile => HasSurface(screen, tile, board, false) || HasSurface(screen, tile, board, true));
    }

    internal static Point? ChooseTile(Bitmap screen, ISet<Point> opened)
    {
        Board board = IdentifyBoard(screen);
        return board == Board.None ? null : ChooseTile(screen, opened, board, FindDestination(screen, board));
    }

    private static Point? ChooseTile(Bitmap screen, ISet<Point> excluded, Board board, Point? destination,
        IDictionary<Point, int> route = null, bool keepDirection = false)
    {
        var revealed = Cells.Where(tile => tile == Entrance || IsRevealedTile(screen, tile)).ToArray();
        int nearestRevealed = keepDirection && destination.HasValue
            ? revealed.Min(tile => DistanceTo(tile, destination.Value)) : int.MaxValue;
        return Cells.Where(tile => !excluded.Contains(tile) && Openable(screen, tile, board) &&
            (!keepDirection || !destination.HasValue || RouteCost(route, tile) < int.MaxValue ||
                DistanceTo(tile, destination.Value) < nearestRevealed) &&
            revealed.Any(neighbor => Adjacent(tile, neighbor)))
            .OrderBy(tile => RouteCost(route, tile))
            .ThenBy(tile => destination.HasValue ? DistanceTo(tile, destination.Value) : tile.Y)
            .ThenBy(tile => tile.Y).Select(tile => (Point?)tile).FirstOrDefault();
    }

    private static bool Adjacent(Point first, Point second)
    {
        return first != second && DistanceTo(first, second) < 8000;
    }

    internal static Dictionary<Point, int> RouteCosts(Point goal, IEnumerable<Point> terrain)
    {
        var unvisited = new HashSet<Point>(terrain);
        var costs = new Dictionary<Point, int> { { goal, 1 } };
        var queue = new Queue<Point>();
        unvisited.Remove(goal);
        queue.Enqueue(goal);
        while (queue.Count > 0)
        {
            Point current = queue.Dequeue();
            foreach (Point next in unvisited.Where(tile => Adjacent(tile, current)).ToArray())
            {
                costs.Add(next, costs[current] + 1);
                unvisited.Remove(next);
                queue.Enqueue(next);
            }
        }
        return costs;
    }

    private static int RouteCost(IDictionary<Point, int> route, Point tile)
    {
        int cost;
        return route != null && route.TryGetValue(tile, out cost) ? cost : int.MaxValue;
    }

    private static Point? FindDestination(Bitmap screen, Board board, int floor = 0)
    {
        if (board == Board.None) return null;
        string[] shape = floor == 3 ? FinalChestOutline : SnowExitOutline;
        double best = floor == 3 ? 0.40 : 0.48;
        Point? result = null;
        foreach (Point tile in Cells)
        {
            if (!HasSurface(screen, tile, board, false) && !HasSurface(screen, tile, board, true)) continue;
            // The faint outline is neutral and brighter than the surrounding tile.
            // Its contrast varies between lit grass, covered grass and snow.
            Color background = SurfaceSamples.Select(s => Pixel(screen, Point.Add(tile, (Size)s)))
                .OrderBy(c => c.R).ElementAt(SurfaceSamples.Length / 2);
            bool darkSnow = board == Board.Snow && HasSurface(screen, tile, board, false);
            foreach (int contrast in new[] { 0, 13, 24 })
            for (int shift = -2; shift <= 2; shift++)
            {
                int intersection = 0, union = 0;
                for (int row = 0; row < shape.Length; row++)
                for (int column = 0; column < shape[row].Length; column++)
                {
                    Color c = Pixel(screen, new Point(tile.X - 24 + column * 2 + shift, tile.Y - 26 + row * 2));
                    bool outline = contrast == 0
                        ? darkSnow && c.R >= 48 && c.G >= 63 && c.B >= 76
                        : c.R >= background.R + contrast && c.G >= background.G + 8 && c.B >= background.B + 6;
                    bool expected = shape[row][column] == '#';
                    if (outline || expected) union++;
                    if (outline && expected) intersection++;
                }
                double score = (double)intersection / union;
                if (score < best) continue;
                best = score;
                result = tile;
            }
        }
        if (result.HasValue || board != Board.Beach || floor == 3) return result;
        result = FindCoveredGrassExit(screen);
        if (result.HasValue || floor != 0) return result;
        return BeachDestination;
    }

    private static Point? FindCoveredGrassExit(Bitmap screen)
    {
        double best = 0.57;
        Point? result = null;
        foreach (Point tile in Cells)
        {
            if (!HasSurface(screen, tile, Board.Beach, false)) continue;
            Color background = Pixel(screen, new Point(tile.X, tile.Y + 23));
            for (int dy = -2; dy <= 2; dy += 2)
            for (int dx = -2; dx <= 2; dx += 2)
            {
                int intersection = 0, union = 0;
                for (int row = 0; row < GrassExitOutline.Length; row++)
                for (int col = 0; col < GrassExitOutline[row].Length; col++)
                {
                    Color color = Pixel(screen, new Point(tile.X - 24 + col * 2 + dx, tile.Y - 26 + row * 2 + dy));
                    bool outline = color.R >= background.R + 14 && color.G >= background.G + 6 &&
                        color.B >= background.B + 11;
                    bool expected = GrassExitOutline[row][col] == '#';
                    if (outline || expected) union++;
                    if (outline && expected) intersection++;
                }
                double score = (double)intersection / union;
                if (score < best) continue;
                best = score;
                result = tile;
            }
        }
        return result;
    }

    private static bool IsBlocked(Bitmap screen, Point tile)
    {
        int red = CountPixels(screen, new Rectangle(tile.X - 17, tile.Y - 15, 34, 31),
            c => c.R >= 143 && c.R >= c.G + 62 && c.R >= c.B + 52);
        return red >= 24;
    }

    private static bool IsEnemy(Bitmap screen, Point tile)
    {
        if (!Cells.Any(other => other != tile && DistanceTo(tile, other) < 8000 && IsBlocked(screen, other)))
            return false;
        return CountPixels(screen, new Rectangle(tile.X - 26, tile.Y - 45, 52, 34),
            c => c.R >= 112 && c.R >= c.G + 45 && c.B >= c.G + 18 && c.R > c.B) >= 24;
    }

    private static bool IsStaminaDrop(Bitmap screen, Point tile)
    {
        return CountPixels(screen, new Rectangle(tile.X - 24, tile.Y - 23, 49, 42),
                c => c.R >= 212 && c.G >= 79 && c.G <= 179 && c.R >= c.G + 49 && c.G >= c.B + 40) >= 70 &&
            CountPixels(screen, new Rectangle(tile.X - 24, tile.Y + 1, 49, 20),
                c => c.G >= 72 && c.G >= c.R + 29 && c.G >= c.B + 34) >= 10;
    }

    private static bool IsRewardChest(Bitmap screen, Point tile)
    {
        var beam = new Rectangle(tile.X - 6, tile.Y - 100, 13, 58);
        if (CountPixels(screen, beam, c => c.R > 210 && c.R >= c.G + 45 && c.R >= c.B + 45) < 30)
            return false;

        var body = new Rectangle(tile.X - 25, tile.Y - 24, 50, 45);
        // The dark crimson reward chest has gold tips and dark metal on both sides of its red lid.
        Func<Color, bool> goldTip = c => c.R >= 230 && c.G >= 123 && c.G >= c.B + 76;
        if (CountPixels(screen, new Rectangle(tile.X - 36, tile.Y - 23, 18, 36), goldTip) >= 7 &&
            CountPixels(screen, new Rectangle(tile.X + 19, tile.Y - 23, 18, 36), goldTip) >= 7 &&
            CountPixels(screen, new Rectangle(tile.X - 23, tile.Y - 23, 46, 35),
                c => c.R >= 95 && c.R < 171 && c.R >= c.G + 48 && c.R >= c.B + 22) >= 38 &&
            CountPixels(screen, body, c => c.R >= 68 && c.R <= 142 && c.G >= 43 && c.G <= 114 &&
                c.B >= 42 && c.B <= 112 && c.R >= c.G + 5 && c.R <= c.G + 28) >= 48)
            return true;

        bool blueChest = CountPixels(screen, body, c => c.B > 175 && c.G > 138 && c.G > c.R + 42) >= 24 &&
            CountPixels(screen, body, c => c.B > 133 && c.B > c.R + 65 && c.B > c.G + 34) >= 20 &&
            (CountPixels(screen, body, c => c.R >= 175 && c.G >= 176 && c.B >= 185) >= 50 ||
                CountPixels(screen, body, c => c.B >= 135 && c.G >= 86 && c.B >= c.R + 47 && c.G >= c.R + 19) >= 150);
        if (blueChest) return true;

        // The white-and-pink reward chest has pink panels on both sides of a pale clasp.
        Func<Color, bool> pinkPanel = c => c.R >= 223 && c.G >= 120 && c.R >= c.G + 22 && c.B >= c.G + 3;
        if (CountPixels(screen, new Rectangle(tile.X - 29, tile.Y - 24, 58, 39),
                c => c.R >= 220 && c.G >= 213 && c.B >= 210) >= 85 &&
            CountPixels(screen, new Rectangle(tile.X - 29, tile.Y - 24, 25, 39), pinkPanel) >= 45 &&
            CountPixels(screen, new Rectangle(tile.X + 5, tile.Y - 24, 25, 39), pinkPanel) >= 45)
            return true;

        Func<Color, bool> teal = c => c.G >= 96 && c.B >= 70 && c.G >= c.R + 28 && c.B >= c.R + 12;
        Func<Color, bool> goldFrame = c => c.R >= 204 && c.G >= 144 && c.G >= c.B + 38;
        // This chest has a turquoise body, ivory clasps and a gold frame under the red beam.
        if (CountPixels(screen, new Rectangle(tile.X - 30, tile.Y - 29, 60, 50), teal) >= 72 &&
            CountPixels(screen, new Rectangle(tile.X - 34, tile.Y - 30, 23, 30), goldFrame) >= 20 &&
            CountPixels(screen, new Rectangle(tile.X + 13, tile.Y - 30, 24, 30), goldFrame) >= 20 &&
            CountPixels(screen, new Rectangle(tile.X - 29, tile.Y - 11, 57, 27),
                c => c.R >= 204 && c.G >= 204 && c.B >= 180) >= 36)
            return true;

        // The lake chest has violet panels and gold wings. The beam animation can darken the body.
        var leftWing = new Rectangle(tile.X - 40, tile.Y - 35, 30, 42);
        var rightWing = new Rectangle(tile.X + 10, tile.Y - 35, 30, 42);
        var center = new Rectangle(tile.X - 13, tile.Y - 24, 26, 28);
        Func<Color, bool> gold = c => c.R >= 215 && c.G >= 144 && c.G >= c.B + 50;
        if (CountPixels(screen, leftWing, gold) >= 24 && CountPixels(screen, rightWing, gold) >= 24 &&
            CountPixels(screen, center,
                c => c.R >= 115 && c.B >= 126 && c.B >= c.G + 47 && c.R >= c.G + 30) >= 22)
            return true;

        Func<Color, bool> shadedGold = c => c.R >= 165 && c.G >= 107 && c.R >= c.G + 16 && c.G >= c.B + 39;
        return CountPixels(screen, leftWing, shadedGold) >= 22 && CountPixels(screen, rightWing, shadedGold) >= 22 &&
            CountPixels(screen, center,
                c => c.R >= 32 && c.B >= 75 && c.B >= c.R + 21 && c.B >= c.G + 39) >= 46;
    }

    private static bool IsFireCardDrop(Bitmap screen, Point tile)
    {
        Func<Color, bool> border = c => c.R >= 235 && c.G >= 155 && c.G >= c.B + 57;
        return CountPixels(screen, new Rectangle(tile.X - 22, tile.Y - 33, 44, 20), border) >= 16 &&
            CountPixels(screen, new Rectangle(tile.X - 22, tile.Y - 13, 44, 33), border) >= 16 &&
            CountPixels(screen, new Rectangle(tile.X - 20, tile.Y - 28, 40, 45),
                c => c.R >= 137 && c.R >= c.G + 59 && c.R >= c.B + 64) >= 145 &&
            CountPixels(screen, new Rectangle(tile.X - 20, tile.Y - 28, 40, 45),
                c => c.R >= 215 && c.G >= 132 && c.B >= 97 && c.R >= c.G + 35 && c.G >= c.B + 12) >= 18;
    }

    private static readonly string[] LightningCardShape = {
        ".......GGG....", "...GGBBBB.G...", "..GGBB...BG...", "..GBB.....B...", "...B..BB......",
        "...B..BB.B.G..", "...GBBBBBB.G..", "...G..BB.B.B..", "..........BB..", ".....B...BB.G.",
        "....GBBBBB.G..", "....GBGGG....."
    };

    private static readonly string[] SmallLightningCardShape = {
        "......GGGB.....", "...GBBBBBBG....", "..G.BB...BG....", "..GBB.....B....", "...B..BB...G...",
        "...G..BBBBBG...", "...G.BBBBB.....", "...G.....B.B...", "....B...B.BBG..", "....GB...BB.G..",
        "....G.BBBBGG...", "......GG......."
    };

    private static bool IsLightningCardDrop(Bitmap screen, Point tile)
    {
        return FindLightningCardDrop(screen, tile).HasValue;
    }

    private static Point? FindLightningCardDrop(Bitmap screen, Point tile)
    {
        var area = new Rectangle(tile.X - 46, tile.Y - 37, 78, 74);
        if (CountPixels(screen, area, IsLightningCardBlue) < 80 ||
            CountPixels(screen, area, IsLightningCardGold) < 26) return null;

        return MatchLightningCard(screen, tile, SmallLightningCardShape, 4, 28, 20, 2, 24, 10) ??
            MatchLightningCard(screen, tile, LightningCardShape, 5, 33, 30, 3, 27, 10);
    }

    private static Point? MatchLightningCard(Bitmap screen, Point tile, string[] pattern, int spacing,
        int left, int top, int step, int minimumBlue, int minimumGold)
    {
        Point? match = null;
        int best = 0;
        for (int dy = -18; dy <= 15; dy += step)
        for (int dx = -30; dx <= 12; dx += step)
        {
            var center = new Point(tile.X + dx, tile.Y + dy);
            int x = center.X - left;
            int y = center.Y - top;
            if (x < 0 || x + (pattern[0].Length - 1) * spacing >= 540 || y < 0 ||
                y + (pattern.Length - 1) * spacing >= 960) continue;
            int blue = 0, gold = 0;
            for (int row = 0; row < pattern.Length; row++)
            for (int col = 0; col < pattern[row].Length; col++)
            {
                char expected = pattern[row][col];
                if (expected == '.') continue;
                Color pixel = Pixel(screen, new Point(x + col * spacing, y + row * spacing));
                if (expected == 'B' && IsLightningCardBlue(pixel)) blue++;
                if (expected == 'G' && IsLightningCardGold(pixel)) gold++;
            }
            int score = blue + gold * 2;
            if (blue >= minimumBlue && gold >= minimumGold && score > best)
            {
                match = center;
                best = score;
            }
        }
        return match;
    }


    private static bool IsLightningCardBlue(Color color)
    {
        return color.B > 145 && color.B > color.R + 52 && color.G > color.R + 20;
    }

    private static bool IsLightningCardGold(Color color)
    {
        return color.R > 195 && color.G > 137 && color.G > color.B + 46;
    }

    private static bool IsLargeLoot(Bitmap screen, Point tile)
    {
        if (IsFireCardDrop(screen, tile)) return true;
        int pink = CountPixels(screen, new Rectangle(tile.X - 24, tile.Y - 32, 49, 55),
            c => c.R >= 193 && c.B >= 160 && c.R >= c.G + 48 && c.B >= c.G + 42);
        if (pink >= 185) return true;

        int gold = CountPixels(screen, new Rectangle(tile.X - 24, tile.Y - 32, 49, 38),
            c => c.R >= 222 && c.G >= 147 && c.G >= c.B + 46);
        if (gold < 55) return false;

        return CountPixels(screen, new Rectangle(tile.X - 24, tile.Y + 4, 49, 19),
                c => c.R >= 105 && c.R <= 225 && c.R >= c.G + 24 && c.G >= c.B + 19) >= 100 ||
            CountPixels(screen, new Rectangle(tile.X - 5, tile.Y - 85, 11, 42),
                c => c.R >= 238 && c.G >= 172 && c.G >= c.B + 21) >= 35;
    }

    private static bool IsPortal(Bitmap screen, Point tile)
    {
        return CountPixels(screen, new Rectangle(tile.X - 19, tile.Y - 39, 38, 33),
                c => c.B >= 186 && c.B > c.R + 30 && c.R > c.G + 44) >= 18 &&
            CountPixels(screen, new Rectangle(tile.X - 25, tile.Y + 7, 50, 18),
                c => c.R >= 155 && c.B >= 178 && c.G >= 88 && c.B > c.G + 30) >= 19;
    }

    private static int CountPixels(Bitmap screen, Rectangle region, Func<Color, bool> matches)
    {
        int count = 0;
        for (int y = region.Top; y < region.Bottom; y += 2)
        for (int x = region.Left; x < region.Right; x += 2)
            if (matches(Pixel(screen, new Point(x, y)))) count++;
        return count;
    }

    private static int DistanceTo(Point tile, Point destination)
    {
        int dx = tile.X - destination.X, dy = tile.Y - destination.Y;
        return dx * dx + dy * dy;
    }

    internal static Marker ReadMarker(Bitmap screen, Point tile)
    {
        Board board = IdentifyBoard(screen);
        return ReadMarker(screen, tile, board, FindDestination(screen, board));
    }

    private static Marker ReadMarker(Bitmap screen, Point tile, Board board, Point? destination)
    {
        if (tile == Entrance) return Marker.Empty;
        if (IsStaminaDrop(screen, tile)) return Marker.Stamina;
        if (IsRewardChest(screen, tile) || (tile != destination && IsLightningCardDrop(screen, tile)))
            return Marker.Loot;
        if (HasSurface(screen, tile, board, true) || HasSurface(screen, tile, board, false)) return Marker.Empty;
        if (IsPortal(screen, tile)) return Marker.Portal;
        if (tile != destination && IsLargeLoot(screen, tile)) return Marker.Loot;
        if (IsBlocked(screen, tile)) return Marker.Empty;
        if (IsEnemy(screen, tile) && (board != Board.Desert ||
            CountPixels(screen, new Rectangle(tile.X - 17, tile.Y - 18, 35, 33),
                c => c.B >= 114 && c.G >= 88 && c.B >= c.R + 12 && c.G <= c.B + 12 && c.R >= 63) >= 24))
            return Marker.Enemy;
        int purple = 0, gold = 0, goldOutsideBeam = 0, strongBlue = 0, red = 0, wood = 0, objectPixels = 0;
        for (int y = tile.Y - 25; y <= tile.Y + 22; y += 2)
        for (int x = tile.X - 26; x <= tile.X + 26; x += 2)
        {
            Color c = Pixel(screen, new Point(x, y));
            if (c.R > 135 && c.B > 130 && c.B > c.G + 45 && c.R > c.G + 35) purple++;
            if (c.R > 213 && c.G > 145 && c.B < 132 && c.G > c.B + 42)
            {
                gold++;
                if (Math.Abs(x - tile.X) > 8) goldOutsideBeam++;
            }
            if (c.B > 136 && c.G > 70 && c.B > c.R + 54 && c.G > c.R + 26) strongBlue++;
            if (c.R > 150 && c.R > c.G + 70 && c.G > c.B + 13) red++;
            if (c.R >= 105 && c.R <= 212 && c.R > c.G + 25 && c.G > c.B + 14) wood++;
            if (Math.Max(c.R, Math.Max(c.G, c.B)) > 115) objectPixels++;
        }
        if (tile == destination)
        {
            if (gold >= 25 && red >= 18) return Marker.Chest;
            if (gold >= 17 && red < 18) return Marker.Gate;
            if (objectPixels < 40) return Marker.Empty;
        }
        if ((wood >= 35 && gold < 16 || wood >= 180 && gold < 70) && purple < 12 && strongBlue < 12) return Marker.Wood;
        if (IsRevealedTile(screen, tile) &&
            (purple >= 15 || strongBlue >= 16 ||
                (gold >= 18 && goldOutsideBeam >= 9) || (red >= 20 && goldOutsideBeam >= 7))) return Marker.Loot;
        if (objectPixels >= 40) return Marker.Unknown;
        return Marker.Empty;
    }

    internal static void Check(Adb adb, string serial, Action<string> log, CancellationToken token)
    {
        using (Bitmap screen = adb.Screenshot(serial, token))
        {
            Board board = RequireBoard(screen);
            int floor = ReadFloor(screen, token);
            log("Đã nhận ra " + ReadMapName(screen, board, token) + ", tầng " + floor + "/3. Chưa gửi cú bấm.");
            Point? goal = FindVisibleGoal(screen, floor) ?? FindDestination(screen, board, floor);
            if (goal.HasValue) log("Vị trí " + (floor == 3 ? "rương" : "cổng") + " " + Describe(goal.Value) + ".");
        }
    }


    internal static void Run(Adb adb, string serial, MissionStep step, Action<string> log, CancellationToken token)
    {
        var opened = new HashSet<Point>();
        var handled = new HashSet<Point>();
        int tiles = 0;
        bool visitedCave = false;
        bool recheckedNoRoute = false;
        bool recheckedFinalLoot = false;
        bool openAfterCombat = false;
        bool inspectedEvent = false;
        bool rewardPending = false;
        RuinsQuest quest = null;
        Bitmap screen = adb.Screenshot(serial, token);
        try
        {
            if (!LooksLikeBoard(screen) && IsCaveOrShop(screen, token))
            {
                FinishCave(adb, serial, step, ref screen, log, token);
                visitedCave = true;
            }
            if (IsEventRewardPopup(screen, token))
            {
                ReplaceScreen(ref screen, DismissEventReward(adb, serial, step, screen, token));
                log("Đã đóng hộp thoại phần thưởng Sự kiện đặc biệt.");
            }
            if (IsSpecialEventPanel(screen, token))
            {
                quest = ReadAndCloseSpecialEvent(adb, serial, step, ref screen, true, log, token);
                inspectedEvent = true;
            }
            if (!LooksLikeBoard(screen))
                ReplaceScreen(ref screen, AiAgent.OpenRuins(adb, serial, screen, token, log));
            Board board = RequireBoard(screen);
            int floor = ReadFloor(screen, token);
            Point? destination = null;
            log("Đang khám phá " + ReadMapName(screen, board, token) + ", tầng " + floor + "/3.");
            while (true)
            {
                token.ThrowIfCancellationRequested();
                Point? goal = FindVisibleGoal(screen, floor);
                destination = goal ?? destination ?? FindDestination(screen, board, floor);
                var markers = Cells.ToDictionary(cell => cell, cell => ReadMarker(screen, cell, board, destination));
                Point? finalChest = floor == 3
                    ? goal ?? (destination.HasValue && markers[destination.Value] == Marker.Chest ? destination : null)
                    : null;

                Point? loot = FindMarked(markers, Marker.Stamina, handled, finalChest) ??
                    (HasVisibleQuestHat(screen, board, quest, floor, destination, handled)
                        ? null : FindMarked(markers, Marker.Loot, handled, destination));
                if (loot.HasValue)
                {
                    Point point = loot.Value;
                    Marker reward = markers[point];

                    Point tap = reward == Marker.Loot ? FindLightningCardDrop(screen, point) ?? point : point;
                    if (!TryTapAndAdvance(adb, serial, step, ref screen, tap,
                        next => ReadMarker(next, point, board, destination) != reward, token, 5500,
                        next => floor == 2 && IsCaveOrShop(next, token)))
                        throw new InvalidOperationException("Chưa xác nhận đã nhặt vật phẩm tại " + Describe(point) + ".");
                    handled.Add(point);

                    recheckedNoRoute = false;
                    recheckedFinalLoot = false;
                    if (!LooksLikeBoard(screen))
                    {
                        FinishCave(adb, serial, step, ref screen, log, token);
                        visitedCave = true;
                    }
                    else log("Đã nhặt " + (reward == Marker.Stamina ? "đùi gà" : "vật phẩm") + " tại " + Describe(point) + ".");
                    continue;
                }

                bool gateReady = floor < 3 &&
                    (goal.HasValue || (destination.HasValue && markers[destination.Value] == Marker.Gate));
                if (finalChest.HasValue && (!inspectedEvent || rewardPending))
                {
                    bool claiming = rewardPending;
                    RuinsQuest observed = ReadAndCloseSpecialEvent(adb, serial, step, ref screen, false, log, token);
                    inspectedEvent = true;
                    rewardPending = false;
                    quest = claiming ? null : observed;
                    if (claiming && observed != null)
                        log("Sự kiện đặc biệt chưa xác nhận hoàn thành; kiểm tra nút Nhận tại Rương Cuối.");
                    continue;
                }

                bool seekQuest = floor > 1 && quest != null && quest.Floor == floor;
                if (quest != null && quest.Floor >= 2 && quest.Floor < floor)
                {
                    int lowerFloor = floor - 1;
                    ChangeFloor(adb, serial, step, ref screen, Entrance, lowerFloor, log, token);
                    board = RequireBoard(screen);
                    floor = lowerFloor;
                    destination = null;
                    opened.Clear();
                    handled.Clear();
                    recheckedNoRoute = recheckedFinalLoot = openAfterCombat = false;
                    continue;
                }
                bool seekBandits = seekQuest && quest.Kind == QuestKind.Bandits;
                if (seekQuest)
                {
                    Bitmap questMap = screen;
                    Point[] targets = Cells.Where(tile => tile != Entrance && tile != destination && !handled.Contains(tile) &&
                        (quest.Kind == QuestKind.Hat ? IsQuestHat(questMap, tile, board) : IsEventBandit(questMap, tile))).ToArray();
                    if (targets.Length == 1)
                    {
                        Point target = targets[0];
                        if (quest.Kind == QuestKind.Hat)
                        {
                            if (!TryTapAndAdvance(adb, serial, step, ref screen, target,
                                next => !IsQuestHat(next, target, board), token, 5500))
                                throw new InvalidOperationException("Chưa xác nhận đã nhặt Mũ Ma Thuật.");
                            log("Đã bấm nhặt Mũ Ma Thuật tại " + Describe(target) + ".");
                        }
                        else if (!ClearEnemy(adb, serial, step, ref screen, target, log, token, eventBandit: true)) return;

                        handled.Add(target);
                        quest = null;
                        rewardPending = true;
                        recheckedNoRoute = false;
                        continue;
                    }
                    if (targets.Length > 1)
                    {
                        log("Có nhiều ô giống mục tiêu " + quest.Description + ". Dừng để tránh bấm nhầm.");
                        return;
                    }
                }

                if (finalChest.HasValue && !seekQuest)
                {
                    if (!recheckedFinalLoot)
                    {
                        recheckedFinalLoot = true;
                        Wait(650, token);
                        ReplaceScreen(ref screen, WaitForFrame(adb, serial, LooksLikeBoard, 4,
                            "bản đồ trước khi dừng ở Rương Cuối", token));
                        continue;
                    }
                    log("Đã thấy Rương Cuối tầng 3 tại " + Describe(finalChest.Value) + ". Dừng trước khi mở rương.");
                    return;
                }

                bool seekCave = step.RuinsSearchSecret && floor == 2 && !visitedCave && !rewardPending;
                Point? portal = seekCave ? FindMarked(markers, Marker.Portal, handled) : null;
                if (portal.HasValue)
                {
                    visitedCave = ExploreCave(adb, serial, step, ref screen, portal.Value, log, token);
                    handled.Add(portal.Value);
                    recheckedNoRoute = false;
                    continue;
                }

                if (gateReady && !seekCave && !seekQuest)
                {
                    Point gate = goal ?? destination.Value;
                    int nextFloor = floor + 1;
                    ChangeFloor(adb, serial, step, ref screen, gate, nextFloor, log, token);
                    board = RequireBoard(screen);
                    floor = nextFloor;
                    destination = null;
                    opened.Clear();
                    handled.Clear();
                    recheckedNoRoute = recheckedFinalLoot = openAfterCombat = false;
                    continue;
                }

                if (!destination.HasValue && !seekQuest)
                {
                    log("Chưa xác định được " + (floor == 3 ? "Rương Cuối" : "cổng lên tầng") + ". Dừng để tránh mở ô sai hướng.");
                    return;
                }

                var locked = new HashSet<Point>(Cells.Where(tile => IsBlocked(screen, tile)));
                var terrain = new HashSet<Point>(Cells.Where(tile => !locked.Contains(tile) &&
                    !opened.Contains(tile) && (HasSurface(screen, tile, board, true) || HasSurface(screen, tile, board, false))));
                Dictionary<Point, int> route = destination.HasValue && !locked.Contains(destination.Value)
                    ? RouteCosts(destination.Value, terrain) : null;
                if (finalChest.HasValue) opened.Add(finalChest.Value);
                Point? candidate = ChooseTile(screen, opened, board, destination, route,
                    keepDirection: !gateReady && !seekQuest && (floor == 1 || !openAfterCombat));
                if (!candidate.HasValue && !recheckedNoRoute)
                {
                    // A reward animation may hide the lit edge or gate for the first captured frame.
                    recheckedNoRoute = true;
                    Wait(950, token);
                    ReplaceScreen(ref screen, WaitForFrame(adb, serial, LooksLikeBoard, 4,
                        "bản đồ sau hiệu ứng", token));
                    board = RequireBoard(screen);
                    destination = null;
                    continue;
                }
                if (candidate.HasValue) recheckedNoRoute = false;
                var enemies = markers.Where(entry => !seekBandits && entry.Value == Marker.Enemy && !handled.Contains(entry.Key))
                    .Select(entry => entry.Key).ToArray();
                bool canReachGateNext = candidate.HasValue && destination.HasValue && !locked.Contains(destination.Value) &&
                    (candidate.Value == destination.Value || Adjacent(candidate.Value, destination.Value));
                bool hasBlueCard = !canReachGateNext && enemies.Length > 0 && HasCard(screen, BlueCard);
                bool shouldOpenTile = candidate.HasValue && (openAfterCombat || (gateReady && seekCave) || seekQuest);
                Point? enemy = destination.HasValue && !shouldOpenTile
                    ? ChooseBlockingEnemy(destination.Value, candidate, terrain, locked, enemies, hasBlueCard ? 0 : 2)
                    : null;
                bool clearingToSearch = (gateReady && seekCave || seekQuest) && !candidate.HasValue;
                if (clearingToSearch)
                {
                    enemy = enemies.Select(point => new
                        {
                            Enemy = point,
                            Unlocked = locked.Count(tile => Adjacent(tile, point) &&
                                !enemies.Any(other => other != point && Adjacent(tile, other)))
                        })
                        .Where(entry => entry.Unlocked > 0)
                        .OrderByDescending(entry => entry.Unlocked)
                        .ThenBy(entry => DistanceTo(entry.Enemy, destination ?? Entrance))
                        .Select(entry => (Point?)entry.Enemy).FirstOrDefault();
                }
                bool canClearEnemy = enemy.HasValue && (hasBlueCard || ReadEnergy(screen, token) >= 2);

                if (canClearEnemy)
                {
                    log((clearingToSearch ? "Xử lý quái để mở thêm ô tìm " + (seekQuest ? "mục tiêu nhiệm vụ" : "Hang Động Bí Ẩn") + " tại " :
                        "Xử lý quái chặn đường tại ") + Describe(enemy.Value) + ".");
                    if (!ClearEnemy(adb, serial, step, ref screen, enemy.Value, log, token)) return;
                    board = RequireBoard(screen);
                    openAfterCombat = true;
                    handled.Add(enemy.Value);
                    recheckedNoRoute = false;
                    continue;
                }

                if (enemy.HasValue && !candidate.HasValue)
                {
                    log("Quái đang chặn đường tới mục tiêu. Đã hết thẻ xanh và chưa đủ 2 thể lực để đánh.");
                    return;
                }

                if (candidate.HasValue)
                {
                    if (tiles >= step.BeachTileLimit)
                    {
                        log("Đã đạt giới hạn " + step.BeachTileLimit + " ô trong lượt này.");
                        return;
                    }
                    if (ReadEnergy(screen, token) == 0)
                    {
                        log(seekQuest ? "Đã hết thể lực. Dừng ở tầng " + floor + " để tiếp tục " + quest.Description + " khi thể lực hồi." :
                            seekCave ? "Đã hết thể lực. Dừng ở tầng 2 để tìm tiếp Hang Động Bí Ẩn khi thể lực hồi." :
                            "Đã hết thể lực. Có thể chạy lại sau khi thể lực hồi.");
                        return;
                    }
                    Point tile = candidate.Value;
                    Func<Bitmap, bool> isRevealed = next =>
                        (floor == 3 && !finalChest.HasValue && FindVisibleGoal(next, floor).HasValue) ||
                        (tile != destination && IsLightningCardDrop(next, tile)) ||
                        (!HasSurface(next, tile, board, true) && !HasSurface(next, tile, board, false) &&
                            (IsRevealedTile(next, tile) || IsRewardChest(next, tile) || IsStaminaDrop(next, tile) ||
                                (tile != destination && IsLargeLoot(next, tile)) ||
                                (seekQuest && quest.Kind == QuestKind.Hat && IsQuestHat(next, tile, board)) ||
                                (seekQuest && quest.Kind == QuestKind.Bandits && IsEventBandit(next, tile))));
                    bool revealed = TryTapAndAdvance(adb, serial, step, ref screen, tile, isRevealed, token, 4000);
                    if (!revealed && Openable(screen, tile, board) && ReadEnergy(screen, token) > 0)
                    {
                        log("Chưa xác nhận đã mở ô " + Describe(tile) + ". Bấm lại một lần.");
                        revealed = TryTapAndAdvance(adb, serial, step, ref screen, tile, isRevealed, token, 4000);
                    }
                    openAfterCombat = !revealed && openAfterCombat;
                    opened.Add(tile);
                    if (!revealed)
                    {
                        log("Chưa xác nhận đã mở ô " + Describe(tile) + ". Bỏ qua ô này và tìm ô sáng liền kề khác.");
                        continue;
                    }
                    tiles++;
                    log("Đã mở ô " + Describe(tile) + ".");
                    continue;
                }

                if (!gateReady && route != null)
                {
                    var revealed = new HashSet<Point>(Cells.Where(tile => tile == Entrance ||
                        (markers[tile] == Marker.Empty && IsRevealedTile(screen, tile))));
                    Point[] obstacles = markers.Where(entry => entry.Value == Marker.Wood)
                        .Select(entry => entry.Key).ToArray();
                    Point? wood = ChooseBlockingWood(route, revealed, obstacles, handled);
                    if (wood.HasValue && ReadEnergy(screen, token) > 0 && HasCard(screen, RedCard))
                    {
                        CastCard(adb, serial, step, ref screen, RedCard, wood.Value, board, Marker.Wood, token);
                        handled.Add(wood.Value);
                        recheckedNoRoute = false;
                        log("Đã dùng Thuật Cầu Lửa để phá cọc gỗ chặn đường tại " + Describe(wood.Value) + ".");
                        continue;
                    }
                }

                log(seekQuest ? "Chưa " + quest.Description + " được ở tầng " + floor + ". Không còn ô sáng liền kề để kiểm tra." :
                    seekCave ? "Chưa tìm thấy Hang Động Bí Ẩn. Dừng ở tầng 2 vì không còn ô sáng để kiểm tra." :
                    "Không còn ô sáng liền kề vùng đã khám phá để mở tiếp.");
                return;
            }
        }
        finally { screen.Dispose(); }
    }

    internal static Point? ChooseBlockingEnemy(Point goal, Point? openTile, ISet<Point> terrain,
        ISet<Point> locked, Point[] enemies, int fightCost)
    {
        if (openTile.HasValue && !locked.Contains(goal) &&
            (openTile.Value == goal || Adjacent(openTile.Value, goal))) return null;
        int bestCost = openTile.HasValue && !locked.Contains(goal)
            ? RouteCost(RouteCosts(goal, terrain), openTile.Value) : int.MaxValue;
        Point? bestEnemy = null;
        foreach (Point enemy in enemies)
        {
            Point[] unlocked = locked.Where(tile => Adjacent(tile, enemy) &&
                !enemies.Any(other => other != enemy && Adjacent(tile, other))).ToArray();
            if (unlocked.Length == 0 || (locked.Contains(goal) && !unlocked.Contains(goal))) continue;

            var route = RouteCosts(goal, terrain.Concat(unlocked));
            int cost = unlocked.Min(tile => RouteCost(route, tile));
            if (cost == int.MaxValue || cost + fightCost >= bestCost) continue;
            bestCost = cost + fightCost;
            bestEnemy = enemy;
        }
        return bestEnemy;
    }

    internal static Point? ChooseBlockingWood(IDictionary<Point, int> route, ISet<Point> revealed,
        Point[] obstacles, ISet<Point> handled)
    {
        return obstacles.Where(wood => !handled.Contains(wood) && revealed.Any(tile => Adjacent(tile, wood)))
            .SelectMany(wood => route.Where(entry => !revealed.Contains(entry.Key) && Adjacent(entry.Key, wood) &&
                !revealed.Any(tile => Adjacent(tile, entry.Key)) &&
                !obstacles.Any(other => other != wood && !handled.Contains(other) && Adjacent(other, entry.Key)))
                .Select(entry => new { Wood = wood, Cost = entry.Value }))
            .OrderBy(entry => entry.Cost)
            .Select(entry => (Point?)entry.Wood).FirstOrDefault();
    }

    private static Point? FindMarked(Dictionary<Point, Marker> markers, Marker kind, ISet<Point> ignored, Point? exclude = null)
    {
        return Cells.Where(cell => cell != exclude && !ignored.Contains(cell) && markers[cell] == kind)
            .Select(cell => (Point?)cell).FirstOrDefault();
    }

    private static readonly byte[] GateIcon = Convert.FromBase64String("UlFSISQhOTg5OTg5OTg5QkFCOTw5KSQpKSQpKSQpGBAQGBAQISAQGBAQGBAIKSQpKSQpGBAIMRgY/+t7/+t7lIZCMRgYGBQQMTQ5MRgY/9tr/9dj/9dj/9trAAAAKRgYMTg5MRwYMRwY975K975KpX0xMRwYMRgYMTQ5MRwYMRwYvYYxtYIphFkhMRwYMRwYKSQpMRwYMRwYc00ha0EYWjgYMRwYMRwYc3VzMTQ5c21rc21rc3Frc21rc21re3Vz");
    private static readonly byte[] ChestIcon = Convert.FromBase64String("IDppMj1q25O74006//fsxzxkQElsK0Rw/tI35T8I9zwA/9lR/9g/50EM7z8J/I0u+7Yd9UsB904A/81E/cw2/VQS/UwAwCwA9ZEE2C4A2S4A+qEZ/pQS2yoA4SkAxCUA/6kKwh8BzCYM9+BU9t1guUkFxyUD3lcK+sQm/a0U/bQRJY7yJqT36oQA/7Ib+8Qmb1EGRgsAQwIArLtcZambcUwSRgYDelMAelMA+rMTvyMBvCQAuSUAuSQCryUA/LQK");

    private static bool IsGoldFinalChest(Bitmap screen, Point tile)
    {
        Func<Color, bool> gold = c => c.R >= 222 && c.G >= 143 && c.G >= c.B + 80;
        return CountPixels(screen, new Rectangle(tile.X - 29, tile.Y - 24, 18, 38), gold) >= 30 &&
            CountPixels(screen, new Rectangle(tile.X + 11, tile.Y - 24, 18, 38), gold) >= 30 &&
            CountPixels(screen, new Rectangle(tile.X - 25, tile.Y - 26, 50, 42),
                c => c.R >= 175 && c.R >= c.G + 57 && c.G >= c.B + 21) >= 95 &&
            CountPixels(screen, new Rectangle(tile.X - 10, tile.Y - 5, 21, 18),
                c => c.B >= 175 && c.G >= 107 && c.B >= c.R + 68 && c.G >= c.R + 34) >= 12;
    }

    internal static Point? FindVisibleGoal(Bitmap screen, int floor)
    {
        foreach (Point tile in Cells)
        {
            int brightGold = CountPixels(screen, new Rectangle(tile.X - 20, tile.Y - 24, 40, 38),
                c => c.R > 212 && c.G > 142 && c.G > c.B + 40);
            if (brightGold < 15) continue;
            if (floor == 3 && IsGoldFinalChest(screen, tile)) return tile;
            byte[] pixels = floor == 3 ? ChestIcon : GateIcon;
            for (int dy = -3; dy <= 3; dy += 3)
            for (int dx = -3; dx <= 3; dx += 3)
            {
                int matched = 0;
                for (int row = 0; row < 8; row++)
                for (int column = 0; column < 8; column++)
                {
                    Color c = Pixel(screen, new Point(tile.X - 23 + column * 6 + dx, tile.Y - 26 + row * 6 + dy));
                    int k = (row * 8 + column) * 3;
                    if (Math.Abs(c.R - pixels[k]) + Math.Abs(c.G - pixels[k + 1]) + Math.Abs(c.B - pixels[k + 2]) <= 95)
                        matched++;
                }
                if (matched >= 46) return tile;
            }
        }
        return null;
    }

    private static int ReadFloor(Bitmap screen, CancellationToken token)
    {
        int floor = TryReadFloor(screen, token);
        if (floor != 0) return floor;
        throw new InvalidOperationException("Chưa đọc rõ tầng Di Tích Viễn Cổ. Hãy đóng hộp thoại và kiểm tra dòng Tầng.");
    }

    internal static int TryReadFloor(Bitmap screen, CancellationToken token)
    {
        string text = ReadArea(screen, new Rectangle(193, 51, 152, 35), token, normalize: false);
        Match match = Regex.Match(TextRecognition.Normalize(text), @"(?:tang\s*)?([123])\s*3\b");
        if (!match.Success)
        {
            text = ReadArea(screen, new Rectangle(272, 56, 46, 23), token, normalize: false);
            match = Regex.Match(TextRecognition.Normalize(text), @"^([123])\s+3$");
        }
        return match.Success ? int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) : ReadFloorGlyph(screen);
    }

    private static int ReadFloorGlyph(Bitmap screen)
    {
        // The gold digits have the same shape on the different map backgrounds.
        string[] one = { "...##.....", ".####.....", "#####.....", "...##.....", "...##.....", "...##.....",
            "...##.....", "...##.....", "...##.....", "...##.....", "...##.....", "...##....." };
        string[] two = { ".#####....", "###.###...", "##...##...", ".....##...", ".....##...", "....###...",
            "....##....", "..###.....", "..##......", ".##.......", "########..", "########.." };
        string[] three = { ".#####....", "###.###...", "##...###..", ".....##...", ".....##...", "..####....",
            "....###...", ".....##...", ".....###..", "##...###..", "#######...", "..###....#" };
        string[] denominator = { ".######...", ".##..##...", "##....##..", "......##..", ".....##...", "...####...",
            ".....##...", "......##..", "......##..", "##....##..", ".######...", "..####...." };
        Func<int, int, bool> ink = (x, y) => {
            Color c = Pixel(screen, new Point(x, y));
            return c.R >= 235 && c.G >= 180 && c.B < 130;
        };
        Func<string[], int, int> difference = (glyph, x) => {
            int count = 0;
            for (int y = 0; y < glyph.Length; y++)
                for (int col = 0; col < glyph[y].Length; col++)
                    if (ink(x + col, 62 + y) != (glyph[y][col] == '#')) count++;
            return count;
        };
        if (difference(denominator, 297) > 10) return 0;
        int[] scores = { difference(one, 281), difference(two, 281), difference(three, 281) };
        int best = Array.IndexOf(scores, scores.Min());
        return scores[best] <= 8 && scores.Where((score, index) => index != best).Min() >= scores[best] + 6 ? best + 1 : 0;
    }

    private static int ReadEnergy(Bitmap screen, CancellationToken token)
    {
        string text = ReadArea(screen, new Rectangle(50, 19, 60, 24), token, normalize: false);
        Match match = Regex.Match(text, @"\b(\d{1,2})\s*[/Il|]\s*30\b");
        if (!match.Success)
        {
            text = ReadArea(screen, new Rectangle(57, 24, 58, 21), token, normalize: false);
            match = Regex.Match(text, @"^\s*(\d{1,2})\s*/\s*30\s*$");
        }
        if (!match.Success)
            throw new InvalidOperationException("Chưa đọc rõ số đùi gà; dừng tại bản đồ.");
        int energy = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
        if (energy > 30) throw new InvalidOperationException("Số thể lực vượt mức hiển thị của bản đồ.");
        return energy;
    }

    private static bool HasCard(Bitmap screen, Point card)
    {
        int left = int.MaxValue, right = 0, top = int.MaxValue, bottom = 0, ink = 0;
        for (int y = card.Y + 16; y <= card.Y + 34; y++)
        for (int x = card.X + 11; x <= card.X + 28; x++)
        {
            if (!WhiteDigit(Pixel(screen, new Point(x, y)))) continue;
            left = Math.Min(left, x);
            right = Math.Max(right, x);
            top = Math.Min(top, y);
            bottom = Math.Max(bottom, y);
            ink++;
        }
        if (ink < 16 || bottom - top < 7 || bottom - top > 16)
            throw new InvalidOperationException("Chưa đọc rõ số thẻ phép. Dừng trước khi đánh quái.");
        // Zero has two tall vertical strokes with an empty center.
        if (right - left < 5 || right - left > 10) return true;
        int sides = 0, centerInk = 0;
        for (int y = top + 3; y <= bottom - 3; y++)
        {
            if ((WhiteDigit(Pixel(screen, new Point(left, y))) ||
                WhiteDigit(Pixel(screen, new Point(left + 1, y)))) &&
                (WhiteDigit(Pixel(screen, new Point(right, y))) ||
                WhiteDigit(Pixel(screen, new Point(right - 1, y))))) sides++;
            if (WhiteDigit(Pixel(screen, new Point((left + right) / 2, y)))) centerInk++;
        }
        return sides < Math.Max(4, bottom - top - 6) || centerInk > 1;
    }

    private static bool WhiteDigit(Color color)
    {
        return color.R > 195 && color.G > 195 && color.B > 195;
    }

    private static string ReadArea(Bitmap screen, Rectangle area, CancellationToken token, bool normalize = true)
    {
        Point start = ToScreen(screen, area.Location);
        Point end = ToScreen(screen, new Point(area.Right, area.Bottom));
        using (var crop = new Bitmap(area.Width * 3, area.Height * 3, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
        {
            using (Graphics graphics = Graphics.FromImage(crop))
                graphics.DrawImage(screen, new Rectangle(Point.Empty, crop.Size),
                    Rectangle.FromLTRB(start.X, start.Y, end.X, end.Y), GraphicsUnit.Pixel);
            string text = TextRecognition.ReadText(crop, token);
            return normalize ? TextRecognition.Normalize(text) : text;
        }
    }

    private static void ChangeFloor(Adb adb, string serial, MissionStep step, ref Bitmap screen,
        Point stairs, int floor, Action<string> log, CancellationToken token)
    {
        Tap(adb, serial, step, screen, stairs, token);
        ReplaceScreen(ref screen, WaitForFrame(adb, serial, next => LooksLikeBoard(next) &&
            TryReadFloor(next, token) == floor, 12, "tầng " + floor, token));
        log("Đã chuyển tới tầng " + floor + ".");
    }

    private static RuinsQuest ReadAndCloseSpecialEvent(Adb adb, string serial, MissionStep step, ref Bitmap screen,
        bool panelIsOpen, Action<string> log, CancellationToken token)
    {
        using (Bitmap panel = panelIsOpen ? new Bitmap(screen) : OpenSpecialEvent(adb, serial, step, screen, log, token))
        {
            if (panel == null)
            {
                // Close the assistant menu by tapping its noninteractive margin, above the board tiles.
                Tap(adb, serial, step, screen, new Point(275, 91), token);
                ReplaceScreen(ref screen, WaitForFrame(adb, serial, LooksLikeBoard, 6, "bản đồ sau khi kiểm tra trợ lý", token));
                return null;
            }

            RuinsQuest quest = ReadQuest(panel, token);
            bool claimed = ClaimSpecialEventReward(adb, serial, step, panel, log, token);
            using (Bitmap currentPanel = claimed ? adb.Screenshot(serial, token) : new Bitmap(panel))
                if (IsSpecialEventPanel(currentPanel, token))
                    Tap(adb, serial, step, currentPanel, FindEventClose(currentPanel), token);
            ReplaceScreen(ref screen, WaitForFrame(adb, serial, LooksLikeBoard, 8, "bản đồ sau khi đóng Sự kiện đặc biệt", token));
            if (quest != null && !claimed && quest.Floor == 1)
            {
                log("Bỏ qua mục tiêu sự kiện ở tầng 1 theo thiết lập đường đi Di Tích.");
                return null;
            }
            if (quest != null && !claimed)
                log("Sự kiện đặc biệt: " + quest.Description + " ở tầng " + quest.Floor + ".");
            return claimed ? null : quest;
        }
    }

    private static RuinsQuest ReadQuest(Bitmap panel, CancellationToken token)
    {
        string title = ReadArea(panel, new Rectangle(35, 325, 470, 47), token);
        var detailArea = new Rectangle(40, 372, 460, 113);
        string details = ReadArea(panel, detailArea, token);
        QuestKind kind;
        if (details.Contains("mu ma thuat") || title.Contains("ao thuat gia")) kind = QuestKind.Hat;
        else if (title.Contains("thiet phien") || details.Contains("nhom cuop") || details.Contains("danh bai")) kind = QuestKind.Bandits;
        else return null;

        string highlighted = ReadQuestHighlight(panel, detailArea, token);
        Match floor = Regex.Match(highlighted, @"\bt[ao]ng\s*([123])\b");
        if (!floor.Success && !string.IsNullOrWhiteSpace(highlighted))
            floor = Regex.Match(highlighted.Trim(), @"^([123])$");
        if (!floor.Success)
        {
            MatchCollection mentions = Regex.Matches(details, @"\bt[ao]ng\s*([123])\b");
            if (mentions.Count != 1 || CountPixels(panel, detailArea, QuestGreen) < 10) return null;
            floor = mentions[0];
        }
        return new RuinsQuest(kind, int.Parse(floor.Groups[1].Value, CultureInfo.InvariantCulture));
    }

    private static bool QuestGreen(Color color)
    {
        return color.G >= 105 && color.G >= color.R + 33 && color.G >= color.B + 12;
    }

    private static string ReadQuestHighlight(Bitmap screen, Rectangle region, CancellationToken token)
    {
        // Isolate the green phrase before OCR so the stage number in the header cannot be mistaken for it.
        const int scale = 3;
        using (var mask = new Bitmap(region.Width * scale, region.Height * scale))
        using (Graphics graphics = Graphics.FromImage(mask))
        {
            graphics.Clear(Color.White);
            for (int y = 0; y < region.Height; y++)
            for (int x = 0; x < region.Width; x++)
                if (QuestGreen(Pixel(screen, new Point(region.X + x, region.Y + y))))
                    graphics.FillRectangle(Brushes.Black, x * scale, y * scale, scale, scale);
            return TextRecognition.Normalize(TextRecognition.ReadText(mask, token));
        }
    }

    private static bool HasVisibleQuestHat(Bitmap screen, Board board, RuinsQuest quest, int floor,
        Point? destination, ISet<Point> handled)
    {
        return quest != null && quest.Floor == floor && quest.Kind == QuestKind.Hat &&
            Cells.Any(tile => tile != Entrance && tile != destination && !handled.Contains(tile) && IsQuestHat(screen, tile, board));
    }

    private static readonly string[] QuestHatShape = {
        ".........DD..", "......DDBBBD.", ".....DBBBBBB.", ".DDDDBBBBBBBD", "DBB.BBBBBBD..",
        "BBBG.BBBBB...", "BBB.GBBB.B...", "DBBBG.GGGDDD.", ".BBBB..GG..B.", ".DBBBB.GGDBBD", "..DBBBBDBBDBD"
    };

    private static bool IsQuestHat(Bitmap screen, Point tile, Board board)
    {
        if (HasSurface(screen, tile, board, true) || HasSurface(screen, tile, board, false)) return false;
        Rectangle area = new Rectangle(tile.X - 25, tile.Y - 42, 51, 55);
        if (CountPixels(screen, area, c => MatchesHatColor(c, 'B')) < 35 ||
            CountPixels(screen, area, c => MatchesHatColor(c, 'G')) < 8) return false;

        for (int size = 3; size <= 5; size++)
        for (int dy = -32; dy <= 0; dy += 4)
        for (int dx = -8; dx <= 8; dx += 4)
        {
            int blue = 0, gold = 0, outline = 0;
            for (int row = 0; row < QuestHatShape.Length; row++)
            for (int col = 0; col < QuestHatShape[row].Length; col++)
            {
                char expected = QuestHatShape[row][col];
                if (expected == '.') continue;
                Color pixel = Pixel(screen, new Point(tile.X + dx + size * (col - 6), tile.Y + dy + size * (row - 5)));
                if (!MatchesHatColor(pixel, expected)) continue;
                if (expected == 'B') blue++;
                else if (expected == 'G') gold++;
                else outline++;
            }
            if (blue >= 31 && gold >= 7 && outline >= 8) return true;
        }
        return false;
    }

    private static bool MatchesHatColor(Color color, char expected)
    {
        if (expected == 'B') return color.B >= color.R + 45 && color.G >= color.R + 20;
        if (expected == 'G') return color.R > 145 && color.G > 80 && color.G > color.B + 30;
        return color.R < 60 && color.G < 63 && color.B < 73;
    }

    private static Bitmap OpenSpecialEvent(Adb adb, string serial, MissionStep step, Bitmap screen,
        Action<string> log, CancellationToken token)
    {
        bool menuOpen = IsSpecialEventMenu(screen, token);
        if (!menuOpen) Tap(adb, serial, step, screen, ExplorationAssistant, token);
        using (Bitmap menu = menuOpen ? new Bitmap(screen) :
            TryWaitForFrame(adb, serial, next => IsSpecialEventMenu(next, token), 4, token))
        {
            if (menu == null)
            {
                log("Chưa thấy mục Sự kiện đặc biệt trong Trợ Lý Khám Phá.");
                return null;
            }
            Tap(adb, serial, step, menu, new Point(381, 675), token);
        }
        Bitmap panel = TryWaitForFrame(adb, serial, next => IsSpecialEventPanel(next, token), 8, token);
        log(panel == null ? "Chưa thấy bảng Sự kiện đặc biệt." : "Đã mở Sự kiện đặc biệt.");
        return panel;
    }

    private static bool IsSpecialEventMenu(Bitmap screen, CancellationToken token)
    {
        return IsSpecialEventLabel(ReadArea(screen, new Rectangle(290, 640, 180, 72), token));
    }

    private static bool IsSpecialEventPanel(Bitmap screen, CancellationToken token)
    {
        return IsSpecialEventLabel(ReadArea(screen, new Rectangle(125, 66, 290, 82), token));
    }

    private static bool IsSpecialEventLabel(string text)
    {
        return Regex.IsMatch(text, @"\bki[eo]n\s+d[ai]c\s+bi[eo]t\b");
    }

    private static Point FindEventClose(Bitmap panel)
    {
        return CountPixels(panel, new Rectangle(504, 72, 24, 30),
            c => c.R > 218 && c.G > 218 && c.B > 218) >= 60
            ? new Point(515, 86) : new Point(496, 120);
    }

    private static bool ClaimSpecialEventReward(Adb adb, string serial, MissionStep step, Bitmap panel,
        Action<string> log, CancellationToken token)
    {
        foreach (int y in new[] { 800, 828 })
        {
            Rectangle button = new Rectangle(186, y - 16, 168, 34);
            bool green = CountPixels(panel, button, c => c.G > 135 && c.G > c.R + 24 && c.G > c.B + 48) >= 300;
            if (!green) continue;
            string label = ReadArea(panel, button, token);
            string details = ReadArea(panel, new Rectangle(40, 380, 460, 100), token);
            if (label.Trim() != "nhan" && !details.Contains("nhan thu")) continue;

            Tap(adb, serial, step, panel, new Point(270, y), token);
            using (Bitmap reward = WaitForFrame(adb, serial, next => IsEventRewardPopup(next, token),
                7, "xác nhận phần thưởng Sự kiện đặc biệt", token))
            using (Bitmap closed = DismissEventReward(adb, serial, step, reward, token)) { }
            log("Đã nhận thưởng Sự kiện đặc biệt.");
            return true;
        }
        return false;
    }

    private static bool IsEventRewardPopup(Bitmap screen, CancellationToken token)
    {
        var heading = new Rectangle(75, 275, 390, 96);
        int gold = CountPixels(screen, heading, c => c.R >= 222 && c.G >= 165 && c.G >= c.B + 65);
        if (gold < 200) return false;

        string title = ReadArea(screen, heading, token);
        if (Regex.IsMatch(title, @"\bchuc\s+mung\s+nh[ao]n\b")) return true;

        string dismiss = ReadArea(screen, new Rectangle(142, 588, 256, 39), token);
        return dismiss.Contains("bat ky dau") && dismiss.Contains("de dong");
    }

    private static Bitmap DismissEventReward(Adb adb, string serial, MissionStep step, Bitmap reward, CancellationToken token)
    {
        Tap(adb, serial, step, reward, new Point(270, 627), token);
        return WaitForFrame(adb, serial, next => IsSpecialEventPanel(next, token) || LooksLikeBoard(next), 8,
            "bảng Sự kiện đặc biệt sau khi đóng phần thưởng", token);
    }

    private static readonly byte[] EventBanditBadge = Convert.FromBase64String(
        "vYZaazAYWigYYywYezQYWjQh/+et/+et/+Ot58eEIRAIY0Eh76JjjF0xOSQY9205555j1mlK1mVKShwIQhwI76pj77Zj1nVKhDwI");

    private static readonly byte[] LakeBanditBadge = Convert.FromBase64String(
        "UiQI/++1/+ut/++1tXkYnDQQ/75r1mlK975reygItTwQ3n1S1mVK1mVKGAgAORwI77Zj77Jj77prjEEIGAwAxkkY975reygIe1Ex");

    private static bool IsEventBandit(Bitmap screen, Point cell)
    {
        return MatchesEventBanditBadge(screen, cell, LakeBanditBadge, -38, 72) ||
            MatchesEventBanditBadge(screen, cell, EventBanditBadge, -43, 100);
    }

    private static bool MatchesEventBanditBadge(Bitmap screen, Point cell, byte[] badge, int yOffset, int tolerance)
    {
        for (int dy = -4; dy <= 4; dy += 2)
        for (int dx = -4; dx <= 4; dx += 2)
        {
            int matches = 0;
            for (int row = 0; row < 5; row++)
            for (int col = 0; col < 5; col++)
            {
                Color c = Pixel(screen, new Point(cell.X + 20 + dx + col * 5, cell.Y + yOffset + dy + row * 5));
                int i = 3 * (row * 5 + col);
                if (Math.Abs(c.R - badge[i]) + Math.Abs(c.G - badge[i + 1]) +
                    Math.Abs(c.B - badge[i + 2]) <= tolerance) matches++;
            }
            if (matches >= 21) return true;
        }
        return false;
    }

    private static bool ClearEnemy(Adb adb, string serial, MissionStep step, ref Bitmap screen, Point enemy,
        Action<string> log, CancellationToken token, bool eventBandit = false)
    {
        if (HasCard(screen, BlueCard))
        {
            if (eventBandit)
            {
                Tap(adb, serial, step, screen, BlueCard, token);
                Wait(1100, token);
                TapAndAdvance(adb, serial, step, ref screen, enemy,
                    next => !IsEventBandit(next, enemy), token, 11000);
            }
            else CastCard(adb, serial, step, ref screen, BlueCard, enemy, RequireBoard(screen), Marker.Enemy, token);
            log("Đã dùng Thuật Sấm Sét để đánh quái.");
            return true;
        }
        if (ReadEnergy(screen, token) < 2)
        {
            log("Đã hết vé xanh và chưa đủ 2 thể lực để đánh quái.");
            return false;
        }

        Bitmap beforeFight = screen;
        Point[] lockedBeforeFight = Cells.Where(tile => Adjacent(tile, enemy) && IsBlocked(beforeFight, tile)).ToArray();
        Tap(adb, serial, step, screen, enemy, token);
        Rectangle button = new Rectangle(129, 869, 280, 67);
        ReplaceScreen(ref screen, WaitForFrame(adb, serial,
            next => (ReadArea(next, new Rectangle(212, 888, 145, 30), token).Contains("2 chien dau") ||
                ReadArea(next, button, token).Contains("2 chien dau")) &&
                CountPixels(next, new Rectangle(191, 891, 44, 28), c => c.G > 135 && c.G > c.R + 27 && c.G > c.B + 40) >= 12,
            10, "nút Chiến đấu có giá 2 thể lực", token));
        Tap(adb, serial, step, screen, new Point(269, 903), token);
        ReplaceScreen(ref screen, WaitForFrame(adb, serial, next => {
            string hint = ReadArea(next, new Rectangle(76, 540, 386, 68), token);
            return hint.Contains("de dong") || hint.Contains("nhan vao bat") && hint.Contains("vi tri nao");
        },
            150, "kết quả trận đánh", token));
        bool win = ReadArea(screen, new Rectangle(132, 348, 288, 98), token).Contains("chien thang");
        Tap(adb, serial, step, screen, new Point(270, 570), token);
        ReplaceScreen(ref screen, WaitForFrame(adb, serial, LooksLikeBoard, 12, "bản đồ sau trận đánh", token));
        Board board = RequireBoard(screen);
        Bitmap afterFight = screen;
        bool unlockedTile = lockedBeforeFight.Any(tile => Openable(afterFight, tile, board));
        if ((eventBandit ? IsEventBandit(screen, enemy) : IsEnemy(screen, enemy)) || (!win && !unlockedTile))
        {
            log("Chưa xác nhận đã thắng quái; dừng ở bản đồ.");
            return false;
        }
        log("Đã thắng trận và quay lại bản đồ.");
        return true;
    }

    private static void CastCard(Adb adb, string serial, MissionStep step, ref Bitmap screen, Point card, Point tile,
        Board board, Marker expected, CancellationToken token)
    {
        Tap(adb, serial, step, screen, card, token);
        Wait(1100, token);
        TapAndAdvance(adb, serial, step, ref screen, tile,
            next => ReadMarker(next, tile, board, null) != expected, token, 11000);
    }

    private static bool IsCave(Bitmap screen, CancellationToken token)
    {
        string text = ReadArea(screen, new Rectangle(76, 92, 388, 87), token);
        return Regex.IsMatch(text, @"\bhang dong b[if1l] an\b") ||
            (text.Contains("dich chuyen") && text.Contains("quay") && FindCavePortal(screen).HasValue);
    }

    private static bool IsCaveOrShop(Bitmap screen, CancellationToken token)
    {
        return IsCave(screen, token) || IsGoblinShop(screen, token);
    }

    private static bool ExploreCave(Adb adb, string serial, MissionStep step, ref Bitmap screen, Point portal,
        Action<string> log, CancellationToken token)
    {
        Tap(adb, serial, step, screen, portal, token);
        Bitmap cave = TryWaitForFrame(adb, serial, next => !LooksLikeBoard(next) &&
            IsCaveOrShop(next, token), 12, token);
        if (cave == null)
        {
            using (Bitmap latest = adb.Screenshot(serial, token))
            {
                if (!LooksLikeBoard(latest) || TryReadFloor(latest, token) != 2)
                    throw new InvalidOperationException("Chưa xác định được màn hình sau khi bấm cổng bí mật.");
                ReplaceScreen(ref screen, new Bitmap(latest));
            }
            log("Ô " + Describe(portal) + " không mở Hang Động Bí Ẩn. Tiếp tục đường tới cổng lên tầng.");
            return false;
        }
        ReplaceScreen(ref screen, cave);
        FinishCave(adb, serial, step, ref screen, log, token);
        return true;
    }

    private static void FinishCave(Adb adb, string serial, MissionStep step, ref Bitmap screen,
        Action<string> log, CancellationToken token)
    {
        bool shopOpen = !IsCave(screen, token);
        if (shopOpen)
        {
            Tap(adb, serial, step, screen, new Point(493, 121), token);
            ReplaceScreen(ref screen, WaitForFrame(adb, serial, next => IsCave(next, token),
                8, "màn hình hang sau khi đóng thương nhân", token));
        }
        // The merchant is a large green NPC in the middle; there are no offers to select.
        bool merchant = shopOpen || CountPixels(screen, new Rectangle(193, 323, 127, 165),
            c => c.G > 100 && c.G > c.B + 43 && c.R > 50 && c.G > c.R + 11) > 100;
        if (merchant) log("Gặp Thương Nhân Goblin. Bỏ qua giao dịch.");
        else
        {
            Point? portal = FindCavePortal(screen);
            foreach (Point point in CaveCells)
            {
                // Both legacy and current layouts place the exit on a playable tile.
                if (DistanceTo(point, portal ?? CaveReturn) < 900 || !IsCaveLoot(screen, point)) continue;
                Tap(adb, serial, step, screen, new Point(point.X, point.Y - 14), token);
                ReplaceScreen(ref screen, WaitForFrame(adb, serial, next => IsCave(next, token) &&
                    !IsCaveLoot(next, point), 8, "xác nhận đã nhặt vật phẩm trong hang tại " + Describe(point), token));
                log("Đã nhặt phần thưởng miễn phí tại " + Describe(point) + ".");
            }
        }

        Point? exitTile = FindCavePortal(screen);
        Point exit = exitTile.HasValue ? new Point(exitTile.Value.X, exitTile.Value.Y - 25) : CaveReturn;
        Tap(adb, serial, step, screen, exit, token);
        ReplaceScreen(ref screen, WaitForFrame(adb, serial, LooksLikeBoard, 12, "bản đồ sau khi rời hang", token));
        log("Đã quay lại từ Hang Động Bí Ẩn.");
    }

    private static Point? FindCavePortal(Bitmap screen)
    {
        foreach (Point point in CaveCells)
        {
            if (Math.Abs(point.X - CaveReturn.X) <= 10 && IsPortal(screen, point)) return point;
        }
        return CountPixels(screen, new Rectangle(CaveReturn.X - 23, CaveReturn.Y - 53, 46, 44),
            c => c.B >= 175 && c.R >= 115 && c.B >= c.G + 50 && c.R >= c.G + 36) >= 45
            ? (Point?)CaveReturn : null;
    }

    private static bool IsCaveLoot(Bitmap screen, Point point)
    {
        return IsFreeCaveLoot(screen, point) || IsStaminaDrop(screen, point) ||
            IsLightningCardDrop(screen, point) || IsLargeLoot(screen, point);
    }

    private static bool IsGoblinShop(Bitmap screen, CancellationToken token)
    {
        return ReadArea(screen, new Rectangle(98, 330, 344, 60), token).Contains("thuong nhan goblin");
    }

    private static bool IsFreeCaveLoot(Bitmap screen, Point point)
    {
        // Only distinctive board loot: purple crystals, gold bags, and blue/red spell cards.
        var bounds = new Rectangle(point.X - 21, point.Y - 26, 42, 48);
        int purple = CountPixels(screen, bounds, c => c.R >= 180 && c.B >= 190 && c.G < 145 && c.B > c.G + 45);
        int gold = CountPixels(screen, bounds, c => c.R >= 222 && c.G >= 157 && c.G > c.B + 60);
        int blue = CountPixels(screen, bounds, c => c.B > 170 && c.G > 95 && c.B > c.R + 60);
        if (purple >= 20 || (gold >= 22 && blue >= 16) ||
            (gold >= 35 && CountPixels(screen, bounds, c => c.R > 165 && c.G > 80 && c.B < 100) >= 48))
            return true;

        var bag = new Rectangle(point.X - 23, point.Y - 39, 47, 50);
        return CountPixels(screen, bag, c => c.R >= 215 && c.G >= 140 && c.G >= c.B + 55) >= 45 &&
            CountPixels(screen, bag, c => c.R >= 125 && c.R <= 208 && c.G >= 77 &&
                c.R >= c.G + 22 && c.G >= c.B + 18) >= 135;
    }

    private static Bitmap WaitForFrame(Adb adb, string serial, Func<Bitmap, bool> matches,
        int seconds, string description, CancellationToken token)
    {
        Bitmap found = TryWaitForFrame(adb, serial, matches, seconds, token);
        if (found == null)
            throw new InvalidOperationException("Chưa thấy " + description + ". Đã dừng bước Di Tích Viễn Cổ.");
        return found;
    }

    private static Bitmap TryWaitForFrame(Adb adb, string serial, Func<Bitmap, bool> matches,
        int seconds, CancellationToken token)
    {
        var clock = new PlaybackControl.Clock();
        do
        {
            Wait(550, token);
            Bitmap next = adb.Screenshot(serial, token);
            try
            {
                if (!matches(next)) continue;
                Bitmap found = next;
                next = null;
                return found;
            }
            finally { if (next != null) next.Dispose(); }
        } while (clock.ElapsedMilliseconds < seconds * 1000L);
        return null;
    }

    private static void ReplaceScreen(ref Bitmap current, Bitmap next)
    {
        current.Dispose();
        current = next;
    }

    private static string ReadMapName(Bitmap screen, Board board, CancellationToken token)
    {
        if (board == Board.MusicCity) return "Thành Phố Âm Nhạc";
        if (board == Board.AncientTemple) return "Thần Miếu Thượng Cổ";
        string name = ReadArea(screen, new Rectangle(145, 10, 250, 45), token, normalize: false).Trim();
        if (Regex.IsMatch(TextRecognition.Normalize(name), @"\bte\s*dan\s+c[uv]\s*long\b")) return "Tế Đàn Cự Long";
        if (board == Board.Beach)
        {
            string title = ReadArea(screen, new Rectangle(127, 17, 278, 35), token);
            if (Regex.IsMatch(title, @"\bho\s*n[\p{L}\d]{2,6}\s+trong\b")) return "Hồ Nước Trong";
        }
        if (board == Board.Desert) return "Sa Mạc Xương Rồng";
        return name.Length > 2 ? name : board == Board.Snow ? "Lâu Đài Tuyết" : "Di Tích Viễn Cổ";
    }

    private static Board RequireBoard(Bitmap screen)
    {
        Board board = IdentifyBoard(screen);
        if (board == Board.None)
            throw new InvalidOperationException("Hãy mở bản đồ Di Tích Viễn Cổ và đóng hộp thoại trước khi chạy.");
        return board;
    }

    private static void TapAndAdvance(Adb adb, string serial, MissionStep step, ref Bitmap current, Point point,
        Func<Bitmap, bool> changed, CancellationToken token, int timeoutMs = 5500)
    {
        if (!TryTapAndAdvance(adb, serial, step, ref current, point, changed, token, timeoutMs))
            throw new InvalidOperationException("Bản đồ chưa cập nhật sau cú bấm. Kiểm tra hộp thoại, địch hoặc số đùi gà.");
    }

    private static bool TryTapAndAdvance(Adb adb, string serial, MissionStep step, ref Bitmap current, Point point,
        Func<Bitmap, bool> changed, CancellationToken token, int timeoutMs, Func<Bitmap, bool> alternate = null)
    {
        Tap(adb, serial, step, current, point, token);
        var clock = new PlaybackControl.Clock();
        bool boardVisible;
        do
        {
            Wait(700, token);
            Bitmap next = adb.Screenshot(serial, token);
            try
            {
                boardVisible = LooksLikeBoard(next);
                if (!boardVisible && (alternate == null || !alternate(next))) continue;
                bool confirmed = !boardVisible || changed(next);
                current.Dispose();
                current = next;
                next = null;
                if (confirmed) return true;
            }
            finally { if (next != null) next.Dispose(); }
        } while (clock.ElapsedMilliseconds < timeoutMs);
        if (!boardVisible) throw new InvalidOperationException("Bản đồ đang bị che sau cú bấm. Dừng tại vị trí hiện tại.");
        return false;
    }

    private static void Tap(Adb adb, string serial, MissionStep step, Bitmap screen, Point point, CancellationToken token)
    {
        adb.Send(serial, step, ToScreen(screen, point), token);
    }

    private static string Describe(Point point)
    {
        return "(" + point.X + ", " + point.Y + ")";
    }

    private static void Wait(int milliseconds, CancellationToken token)
    {
        PlaybackControl.Wait(milliseconds, token);
    }
}
