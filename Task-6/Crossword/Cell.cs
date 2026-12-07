using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Media;

namespace Crossword;

public class Cell : INotifyPropertyChanged
{
    private string _letter = "";
    private string _solution = "";
    private string _number = "";
    private Brush _letterForeground = Brushes.Black;
    private Brush _background = Brushes.White;
    private bool _isReadOnly = true;

    public int Row { get; set; }
    public int Col { get; set; }

    public string Solution
    {
        get => _solution;
        set => _solution = (value ?? "").ToUpperInvariant();
    }

    public string Letter
    {
        get => _letter;
        set
        {
            var v = (value ?? "").ToUpperInvariant();
            if (v.Length > 1) v = v.Substring(v.Length - 1);      // берём последний символ
            if (!string.IsNullOrEmpty(v) && !char.IsLetter(v[0])) v = "";
            if (v == _letter) return;
            _letter = v;
            OnPropertyChanged();
        }
    }

    public string Number
    {
        get => _number;
        set { _number = value; OnPropertyChanged(); }
    }

    public Brush LetterForeground
    {
        get => _letterForeground;
        set { _letterForeground = value; OnPropertyChanged(); }
    }

    public Brush Background
    {
        get => _background;
        set { _background = value; OnPropertyChanged(); }
    }

    public bool IsReadOnly
    {
        get => _isReadOnly;
        set { _isReadOnly = value; OnPropertyChanged(); }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    protected void OnPropertyChanged([CallerMemberName] string? p = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(p));
}