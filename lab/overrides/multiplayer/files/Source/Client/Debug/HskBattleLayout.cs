using System;
using System.Collections.Generic;

namespace Multiplayer.Client;

internal static class HskBattleLayout
{
    internal const int TeamSize = 5;
    private const int Separation = 7;
    private static readonly int[] RowOffsets = { 0, -1, 1, -2, 2, -3, 3 };

    internal readonly record struct Cell(int X, int Z);
    internal sealed record Formation(IReadOnlyList<Cell> Player, IReadOnlyList<Cell> Opponent);

    internal static Formation Plan(Cell origin, Func<Cell, bool> available)
    {
        var player = Side(origin, -1, available);
        var opponent = Side(origin, 1, available);
        return player.Count == TeamSize && opponent.Count == TeamSize ? new Formation(player, opponent) : null;
    }

    private static List<Cell> Side(Cell origin, int direction, Func<Cell, bool> available)
    {
        var positions = new List<Cell>(TeamSize);
        for (int depth = 0; depth <= 2; depth++)
        {
            foreach (int row in RowOffsets)
            {
                var cell = new Cell(origin.X + direction * (Separation + depth), origin.Z + row);
                if (!available(cell))
                    continue;
                positions.Add(cell);
                if (positions.Count == TeamSize)
                    return positions;
            }
        }
        return positions;
    }
}
