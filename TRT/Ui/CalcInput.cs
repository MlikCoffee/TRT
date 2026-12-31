using System;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows.Forms;

namespace TRT;

/// <summary>
/// 数值文本框的简单浮点计算：可输入加减乘除与括号（如 10+2.5*2），
/// 单击回车求值并用结果替换文本，结果保留 3 位小数（0.###）。
/// 只处理能合法解析的表达式；普通文本/非法表达式保持原样。
/// </summary>
internal static class CalcInput
{
    private static readonly ConditionalWeakTable<TextBox, object> Hooked = new();

    /// <summary>递归给 root 下所有 TextBox 挂回车计算（已挂过的跳过）。</summary>
    public static void Hook(Control root)
    {
        foreach (Control c in root.Controls)
        {
            if (c is TextBox tb)
            {
                if (Hooked.TryGetValue(tb, out _)) continue;
                Hooked.Add(tb, new object());
                tb.KeyDown += OnKeyDown;
            }
            else
            {
                Hook(c);
            }
        }
    }

    private static void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode != Keys.Enter || sender is not TextBox tb) return;
        e.Handled = true;
        e.SuppressKeyPress = true;
        string raw = tb.Text ?? "";
        if (!TryEval(raw, out double v)) return;   // 不是表达式/解析失败：保持原样
        double rounded = Math.Round(v, 3, MidpointRounding.AwayFromZero);
        if (rounded == 0) rounded = 0;             // 避免 -0
        tb.Text = rounded.ToString("0.###", CultureInfo.InvariantCulture);
        tb.SelectionStart = tb.Text.Length;
    }

    /// <summary>解析简单四则运算表达式（+ - * / 括号 小数 正负号）。</summary>
    public static bool TryEval(string? text, out double value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;
        string s = text.Trim();
        char first = s[0];
        if (!(char.IsDigit(first) || first == '.' || first == '(' || first == '+' || first == '-'))
            return false;
        try
        {
            var p = new Parser(s);
            double r = p.ParseExpr();
            if (!p.End) return false;
            if (double.IsNaN(r) || double.IsInfinity(r)) return false;
            value = r;
            return true;
        }
        catch { return false; }
    }

    private sealed class Parser
    {
        private readonly string _s;
        private int _i;
        public Parser(string s) { _s = s; }
        public bool End { get { SkipWs(); return _i >= _s.Length; } }
        public void SkipWs() { while (_i < _s.Length && char.IsWhiteSpace(_s[_i])) _i++; }
        private bool Eat(char c) { SkipWs(); if (_i < _s.Length && _s[_i] == c) { _i++; return true; } return false; }

        public double ParseExpr()
        {
            double v = ParseTerm();
            while (true)
            {
                if (Eat('+')) v += ParseTerm();
                else if (Eat('-')) v -= ParseTerm();
                else break;
            }
            return v;
        }

        private double ParseTerm()
        {
            double v = ParseFactor();
            while (true)
            {
                if (Eat('*')) v *= ParseFactor();
                else if (Eat('/'))
                {
                    double d = ParseFactor();
                    if (Math.Abs(d) < 1e-12) throw new DivideByZeroException();
                    v /= d;
                }
                else break;
            }
            return v;
        }

        private double ParseFactor()
        {
            SkipWs();
            if (Eat('+')) return ParseFactor();
            if (Eat('-')) return -ParseFactor();
            if (Eat('('))
            {
                double v = ParseExpr();
                if (!Eat(')')) throw new FormatException();
                return v;
            }
            int start = _i;
            bool dot = false;
            while (_i < _s.Length && (char.IsDigit(_s[_i]) || (_s[_i] == '.' && !dot)))
            {
                if (_s[_i] == '.') dot = true;
                _i++;
            }
            if (_i == start) throw new FormatException();
            return double.Parse(_s.Substring(start, _i - start), NumberStyles.Float, CultureInfo.InvariantCulture);
        }
    }
}
