using System;
using System.Linq;

namespace ConstGenerics.Examples;

/// <summary>A matrix whose size is checked when the code is compiled.</summary>
public class Matrix<int Rows, int Columns>
{
    private readonly double[] _cells;

    public Matrix(double[] cells) => _cells = cells.Length == Rows * Columns ? cells : throw new ArgumentException($"{Rows * Columns} cells are needed", nameof(cells));

    /// <summary>The other matrix needs as many rows as this one has columns.</summary>
    public Matrix<Rows, Other> Times<int Other>(Matrix<Columns, Other> right)
    {
        var cells = new double[Rows * Other];
        for (int row = 0; row < Rows; row++)
        {
            for (int column = 0; column < Other; column++)
            {
                cells[row * Other + column] = Enumerable.Range(0, Columns).Sum(i => _cells[row * Columns + i] * right._cells[i * Other + column]);
            }
        }

        return new(cells);
    }

    /// <summary>The same matrix with a row of zeros below.</summary>
    public Matrix<Rows + 1, Columns> AddRow() => new([.. _cells, .. new double[Columns]]);

    public override string ToString() => $"{Rows}x{Columns}: {string.Join(" ", _cells)}";
}
