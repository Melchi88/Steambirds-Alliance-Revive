using System.Globalization;

namespace SteambirdsShared;

// The formula of a unit's resistance (Settings > Units): the share of each hit the unit takes, in percent, as a function of x = how many pilots
// are near it. A host types one, for example   lower(110-(x*10),10)   = every pilot after the first takes 10 points off the damage the unit
// takes, down to 10%. Written once here so the server (Enemies.Resistance.cs) and the launcher (the editor of Settings > Units, with its
// preview table) read the same text the same way. No code is run: the text is parsed into a small tree of numbers, x, the operators
// + - * / % ^ and these functions:
//   lower(a, b)   a, but not below b (the floor)           upper(a, b)   a, but not above b (the ceiling)
//   min(a, b ...) max(a, b ...) clamp(v, lo, hi) round(a) floor(a) ceil(a) abs(a) sqrt(a) pow(a, b)
// Decimals use a dot (0.5); arguments are separated by commas. The result is a percent of the damage the unit takes (100 = all of it, 50 = half,
// 0 = none); it is cut to 0..MaxPercent, and a result that is not a number counts as 100.
public sealed class ResistanceFormula
{
    public const int MaxLength = 300;
    public const int MaxDepth = 40;
    public const double MaxPercent = 500.0;

    private abstract class Node
    {
        public abstract double Eval(double x);
    }

    private sealed class Number : Node
    {
        private readonly double value;
        public Number(double value) => this.value = value;
        public override double Eval(double x) => value;
    }

    private sealed class Variable : Node
    {
        public override double Eval(double x) => x;
    }

    private sealed class Negate : Node
    {
        private readonly Node inner;
        public Negate(Node inner) => this.inner = inner;
        public override double Eval(double x) => -inner.Eval(x);
    }

    private sealed class Binary : Node
    {
        private readonly char op;
        private readonly Node left, right;

        public Binary(char op, Node left, Node right)
        {
            this.op = op;
            this.left = left;
            this.right = right;
        }

        public override double Eval(double x)
        {
            double a = left.Eval(x), b = right.Eval(x);
            switch (op)
            {
                case '+': return a + b;
                case '-': return a - b;
                case '*': return a * b;
                case '/': return a / b;
                case '%': return b == 0.0 ? double.NaN : a % b;
                default: return Math.Pow(a, b);
            }
        }
    }

    private sealed class Call : Node
    {
        private readonly string name;
        private readonly Node[] args;

        public Call(string name, Node[] args)
        {
            this.name = name;
            this.args = args;
        }

        public override double Eval(double x)
        {
            switch (name)
            {
                case "lower": return Math.Max(args[0].Eval(x), args[1].Eval(x));
                case "upper": return Math.Min(args[0].Eval(x), args[1].Eval(x));
                case "min":
                {
                    double best = args[0].Eval(x);
                    for (int i = 1; i < args.Length; i++) best = Math.Min(best, args[i].Eval(x));
                    return best;
                }
                case "max":
                {
                    double best = args[0].Eval(x);
                    for (int i = 1; i < args.Length; i++) best = Math.Max(best, args[i].Eval(x));
                    return best;
                }
                case "clamp": return Math.Min(Math.Max(args[0].Eval(x), args[1].Eval(x)), args[2].Eval(x));
                case "round": return Math.Round(args[0].Eval(x), MidpointRounding.AwayFromZero);
                case "floor": return Math.Floor(args[0].Eval(x));
                case "ceil": return Math.Ceiling(args[0].Eval(x));
                case "abs": return Math.Abs(args[0].Eval(x));
                case "sqrt": return Math.Sqrt(args[0].Eval(x));
                default: return Math.Pow(args[0].Eval(x), args[1].Eval(x));      // pow
            }
        }
    }

    // The functions, with how many arguments each takes (max = -1: any number from min up).
    private static readonly Dictionary<string, (int Min, int Max)> Functions = new Dictionary<string, (int, int)>(StringComparer.Ordinal)
    {
        ["lower"] = (2, 2), ["upper"] = (2, 2), ["min"] = (2, 8), ["max"] = (2, 8), ["clamp"] = (3, 3),
        ["round"] = (1, 1), ["floor"] = (1, 1), ["ceil"] = (1, 1), ["abs"] = (1, 1), ["sqrt"] = (1, 1), ["pow"] = (2, 2)
    };

    // The names the editor can offer (for its help text).
    public static readonly string[] FunctionNames = { "lower", "upper", "min", "max", "clamp", "round", "floor", "ceil", "abs", "sqrt", "pow" };

    private readonly Node root;

    public string Text { get; }

    private ResistanceFormula(string text, Node root)
    {
        Text = text;
        this.root = root;
    }

    // Reads a formula. error is the problem in plain English (with the place in the text) when it returns false.
    public static bool TryParse(string? text, out ResistanceFormula formula, out string error)
    {
        formula = Always100;
        error = "";
        string source = (text ?? "").Trim();
        if (source.Length == 0)
        {
            error = Msg.T("the formula is empty");
            return false;
        }
        if (source.Length > MaxLength)
        {
            error = Msg.F("the formula is longer than {0} characters", MaxLength);
            return false;
        }
        try
        {
            var parser = new Parser(source);
            Node tree = parser.ParseAll();
            // A formula that gives nothing at all for the first pilots is a typo, not a choice: it must evaluate for 1 to 60 pilots.
            for (int pilots = 1; pilots <= 60; pilots++)
            {
                double value = tree.Eval(pilots);
                if (double.IsNaN(value) || double.IsInfinity(value)) throw new FormatException(Msg.F("the formula has no value for {0} pilot(s) (a division by zero or a root of a negative number)", pilots));
            }
            formula = new ResistanceFormula(source, tree);
            return true;
        }
        catch (FormatException e)
        {
            error = e.Message;
            return false;
        }
    }

    // The formula that never changes the damage: 100 for any number of pilots.
    public static readonly ResistanceFormula Always100 = new ResistanceFormula("100", new Number(100.0));

    // The percent of the damage the unit takes with this many pilots near it (0 to MaxPercent).
    public double Percent(int pilots)
    {
        double value = root.Eval(Math.Max(0, pilots));
        if (double.IsNaN(value)) return 100.0;
        return Math.Clamp(value, 0.0, MaxPercent);
    }

    // The share (1 = all of the hit) for this many pilots.
    public float Share(int pilots) => (float)(Percent(pilots) / 100.0);

    // ------------------------------------------------------------------ the parser

    private sealed class Parser
    {
        private readonly string s;
        private int pos;
        private int depth;

        public Parser(string text) => s = text;

        public Node ParseAll()
        {
            Node tree = ParseSum();
            SkipSpace();
            if (pos < s.Length) throw Fail(Msg.F("unexpected \"{0}\"", s[pos]));
            return tree;
        }

        private FormatException Fail(string what) => new FormatException(Msg.F("{0} at character {1}", what, pos + 1));

        private void SkipSpace()
        {
            while (pos < s.Length && char.IsWhiteSpace(s[pos])) pos++;
        }

        private bool Take(char c)
        {
            SkipSpace();
            if (pos < s.Length && s[pos] == c)
            {
                pos++;
                return true;
            }
            return false;
        }

        private Node ParseSum()
        {
            Node left = ParseProduct();
            while (true)
            {
                SkipSpace();
                if (pos < s.Length && (s[pos] == '+' || s[pos] == '-'))
                {
                    char op = s[pos++];
                    left = new Binary(op, left, ParseProduct());
                }
                else return left;
            }
        }

        private Node ParseProduct()
        {
            Node left = ParseUnary();
            while (true)
            {
                SkipSpace();
                if (pos < s.Length && (s[pos] == '*' || s[pos] == '/' || s[pos] == '%'))
                {
                    char op = s[pos++];
                    left = new Binary(op, left, ParseUnary());
                }
                else return left;
            }
        }

        private Node ParseUnary()
        {
            SkipSpace();
            if (Take('-')) return new Negate(ParseUnary());
            if (Take('+')) return ParseUnary();
            return ParsePower();
        }

        // a ^ b, to the right: 2^3^2 is 2^(3^2); the exponent may carry a sign.
        private Node ParsePower()
        {
            Node left = ParsePrimary();
            if (Take('^')) return new Binary('^', left, ParseUnary());
            return left;
        }

        private Node ParsePrimary()
        {
            SkipSpace();
            if (++depth > MaxDepth) throw Fail(Msg.T("the formula is nested too deeply"));
            try
            {
                if (pos >= s.Length) throw Fail(Msg.T("the formula ends too soon"));
                char c = s[pos];
                if (c == '(')
                {
                    pos++;
                    Node inner = ParseSum();
                    if (!Take(')')) throw Fail(Msg.T("a closing parenthesis is missing"));
                    return inner;
                }
                if (char.IsDigit(c) || c == '.') return ParseNumber();
                if (char.IsLetter(c)) return ParseName();
                throw Fail(Msg.F("unexpected \"{0}\"", c));
            }
            finally
            {
                depth--;
            }
        }

        private Node ParseNumber()
        {
            int start = pos;
            while (pos < s.Length && (char.IsDigit(s[pos]) || s[pos] == '.')) pos++;
            string text = s.Substring(start, pos - start);
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) || double.IsInfinity(value))
            {
                pos = start;
                throw Fail(Msg.F("\"{0}\" is not a number (decimals use a dot)", text));
            }
            return new Number(value);
        }

        private Node ParseName()
        {
            int start = pos;
            while (pos < s.Length && (char.IsLetterOrDigit(s[pos]) || s[pos] == '_')) pos++;
            string name = s.Substring(start, pos - start).ToLowerInvariant();
            SkipSpace();
            if (pos < s.Length && s[pos] == '(')
            {
                if (!Functions.TryGetValue(name, out (int Min, int Max) arity))
                {
                    pos = start;
                    throw Fail(Msg.F("there is no function \"{0}\" (use {1})", name, string.Join(", ", FunctionNames)));
                }
                pos++;
                var args = new List<Node>();
                if (!Take(')'))
                {
                    do args.Add(ParseSum());
                    while (Take(','));
                    if (!Take(')')) throw Fail(Msg.T("a closing parenthesis is missing"));
                }
                if (args.Count < arity.Min || args.Count > arity.Max)
                {
                    pos = start;
                    throw Fail(arity.Min == arity.Max ? Msg.F("{0} takes {1} value(s), not {2}", name, arity.Min, args.Count) : Msg.F("{0} takes {1} to {2} value(s), not {3}", name, arity.Min, arity.Max, args.Count));
                }
                return new Call(name, args.ToArray());
            }
            if (name == "x") return new Variable();
            pos = start;
            throw Fail(Msg.F("\"{0}\" is not known: the only variable is x, the pilots near the unit", name));
        }
    }
}
