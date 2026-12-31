using System;
using System.Linq;

namespace ConstGenerics.Examples;

// Sizes that have to match. Multiplying matrices of the wrong sizes is an error in the editor, not an exception at run time.

internal static class MatrixExample
{
    public static void Run()
    {
        var prices = new Matrix<2, 3>([1, 2, 3, 4, 5, 6]);  // of 3 products in 2 shops
        var basket = new Matrix<3, 1>([1, 0, 2]);           // how many of each
        Matrix<2, 1> totals = prices.Times(basket);         // basket.Times(prices) doesn't compile
        Console.WriteLine(totals);

        // Calculations: the compiler knows the new sizes too.
        Matrix<3, 3> threeShops = prices.AddRow(new Matrix<1, 3>([7, 8, 9]));
        Matrix<3, 4> withTotals = threeShops.Beside(threeShops.Times(basket));
        Console.WriteLine(withTotals);
        Console.WriteLine(withTotals.Transpose());
        Console.WriteLine(threeShops.Times(Matrix.Identity<3>()).Equals(threeShops));
    }
}

public class Matrix<int Rows, int Columns>
{
    private readonly double[] _cells;

    /// <param name="cells">One row after the other.</param>
    public Matrix(double[] cells) =>
        _cells = cells.Length == Rows * Columns ? cells : throw new ArgumentException($"{Rows * Columns} cells are needed", nameof(cells));

    public double this[int row, int column] => _cells[row * Columns + column];

    /// <summary>The other matrix needs as many rows as this one has columns.</summary>
    public Matrix<Rows, Other> Times<int Other>(Matrix<Columns, Other> right) =>
        Matrix.Create<Rows, Other>((row, column) => Enumerable.Range(0, Columns).Sum(i => this[row, i] * right[i, column]));

    public Matrix<Columns, Rows> Transpose() => Matrix.Create<Columns, Rows>((row, column) => this[column, row]);

    public Matrix<Rows + 1, Columns> AddRow(Matrix<1, Columns> row) => new([.. _cells, .. row._cells]);

    /// <summary>The other matrix needs as many rows as this one.</summary>
    public Matrix<Rows, Columns + Other> Beside<int Other>(Matrix<Rows, Other> right) =>
        Matrix.Create<Rows, Columns + Other>((row, column) => column < Columns ? this[row, column] : right[row, column - Columns]);

    public bool Equals(Matrix<Rows, Columns> other) => _cells.SequenceEqual(other._cells);

    public override string ToString() =>
        $"{Rows}x{Columns}: {string.Join(" | ", _cells.Chunk(Columns).Select(row => string.Join(" ", row)))}";
}

public static class Matrix
{
    public static Matrix<Rows, Columns> Create<int Rows, int Columns>(Func<int, int, double> cell) =>
        new([.. from row in Enumerable.Range(0, Rows) from column in Enumerable.Range(0, Columns) select cell(row, column)]);

    public static Matrix<Size, Size> Identity<int Size>() => Create<Size, Size>((row, column) => row == column ? 1 : 0);
}
