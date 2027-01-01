using System.Globalization;

namespace Cadra.Core;

public static class PatternFormula
{
    public static Func<int, int, double> Parse(string text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > 180)
            throw new FormatException("Saisissez une formule de 1 à 180 caractères.");
        var parser = new Parser(text.Replace('×', '*').Replace('÷', '/').Replace('−', '-').Replace("π", "pi").Replace("φ", "phi").Replace("τ", "tau"));
        var formula = parser.Expression();
        if (parser.More) throw new FormatException("Vérifiez la fin de la formule.");
        return (index, count) =>
        {
            var value = formula(index, count);
            if (!double.IsFinite(value) || Math.Abs(value) > 1e12)
                throw new FormatException($"Résultat hors limites pour i = {index}.");
            return value;
        };
    }

    private sealed class Parser(string text)
    {
        private int _at;
        public bool More { get { Space(); return _at < text.Length; } }
        private char Current { get { Space(); return _at < text.Length ? text[_at] : '\0'; } }
        private void Space() { while (_at < text.Length && char.IsWhiteSpace(text[_at])) _at++; }
        private bool Take(char token)
        {
            if (Current != token) return false;
            _at++;
            return true;
        }

        public Func<int, int, double> Expression(int priority = 0)
        {
            var left = Value();
            while (true)
            {
                var op = Current;
                var rank = op switch { '+' or '-' => 1, '*' or '/' or '%' => 2, '^' => 3, _ => 0 };
                if (rank == 0 || rank <= priority) return left;
                _at++;
                var previous = left;
                var right = Expression(op == '^' ? rank - 1 : rank);
                left = (i, n) =>
                {
                    var a = previous(i, n);
                    var b = right(i, n);
                    return op switch { '+' => a + b, '-' => a - b, '*' => a * b, '/' => a / b, '%' => a % b, _ => Math.Pow(a, b) };
                };
            }
        }

        private Func<int, int, double> Value()
        {
            if (Take('+')) return Expression(2);
            if (Take('-'))
            {
                var signed = Expression(2);
                return (i, n) => -signed(i, n);
            }
            if (Take('('))
            {
                var nested = Expression();
                Close();
                return nested;
            }
            Space();
            var start = _at;
            if (char.IsAsciiDigit(Current) || Current == '.')
            {
                while (_at < text.Length && (char.IsAsciiDigit(text[_at]) || text[_at] == '.')) _at++;
                if (!double.TryParse(text[start.._at], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var num))
                    throw new FormatException("Utilisez un point pour les décimales dans les formules.");
                return (_, _) => num;
            }
            while (_at < text.Length && char.IsAsciiLetterOrDigit(text[_at])) _at++;
            if (_at == start) throw new FormatException("Nombre, variable ou parenthèse attendu.");
            var name = text[start.._at].ToLowerInvariant();
            if (!Take('('))
                return name switch
                {
                    "i" => (i, _) => i, "n" => (_, n) => n, "t" => (i, n) => n <= 1 ? 0 : (i - 1d) / (n - 1),
                    "pi" => (_, _) => Math.PI, "tau" => (_, _) => Math.Tau, "phi" => (_, _) => (1 + Math.Sqrt(5)) / 2,
                    "e" => (_, _) => Math.E, "silver" => (_, _) => 1 + Math.Sqrt(2),
                    "goldenangle" => (_, _) => 360 / Math.Pow((1 + Math.Sqrt(5)) / 2, 2),
                    _ => throw new FormatException($"Variable inconnue « {name} ».")
                };

            var argument = Expression();
            var other = Take(',') ? Expression() : null;
            var third = other is not null && Take(',') ? Expression() : null;
            Close();
            if (third is not null)
                return name switch
                {
                    "clamp" => (i, n) => Clamp(argument(i, n), other!(i, n), third(i, n)),
                    "mix" => (i, n) =>
                    {
                        var start = argument(i, n);
                        return start + (other!(i, n) - start) * third(i, n);
                    },
                    _ => throw new FormatException($"Fonction à trois arguments inconnue « {name} ».")
                };
            if (other is not null)
                return name switch
                {
                    "min" => (i, n) => Math.Min(argument(i, n), other(i, n)),
                    "max" => (i, n) => Math.Max(argument(i, n), other(i, n)),
                    "pow" => (i, n) => Math.Pow(argument(i, n), other(i, n)),
                    "hypot" => (i, n) => Math.Sqrt(Math.Pow(argument(i, n), 2) + Math.Pow(other(i, n), 2)),
                    "atan" => (i, n) => Math.Atan2(argument(i, n), other(i, n)),
                    "mod" => (i, n) => PositiveModulo(argument(i, n), other(i, n)),
                    _ => throw new FormatException($"Fonction à deux arguments inconnue « {name} ».")
                };
            Func<double, double> apply = name switch
            {
                "sqrt" => Math.Sqrt, "cbrt" => Math.Cbrt, "exp" => Math.Exp, "sin" => Math.Sin, "cos" => Math.Cos,
                "tan" => Math.Tan, "atan" => Math.Atan, "abs" => Math.Abs, "log" => Math.Log, "log2" => Math.Log2,
                "sind" => x => Math.Sin(x * Math.PI / 180), "cosd" => x => Math.Cos(x * Math.PI / 180),
                "floor" => Math.Floor, "ceil" => Math.Ceiling, "round" => Math.Round,
                "fract" => x => x - Math.Floor(x), "sign" => x => Math.Sign(x),
                "fib" => Fibonacci, "lucas" => x => x == 0 ? 2 : Fibonacci(x - 1) + Fibonacci(x + 1),
                "triangle" => x => 1 - Math.Abs(2 * (x - Math.Floor(x)) - 1),
                _ => throw new FormatException($"Fonction inconnue « {name} ».")
            };
            return (i, n) => apply(argument(i, n));
        }

        private void Close() { if (!Take(')')) throw new FormatException("Parenthèse fermante attendue."); }
    }

    private static double PositiveModulo(double a, double b) => b <= 0 ? double.NaN : a - b * Math.Floor(a / b);
    private static double Clamp(double value, double low, double high) => low <= high ? Math.Clamp(value, low, high) : double.NaN;

    private static double Fibonacci(double value)
    {
        if (!double.IsFinite(value) || value < 0 || value > 58 || Math.Truncate(value) != value)
            throw new FormatException("fib attend un entier de 0 à 58.");
        var a = 0d;
        var b = 1d;
        for (var i = 0; i < value; i++) (a, b) = (b, a + b);
        return a;
    }
}
