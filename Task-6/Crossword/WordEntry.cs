using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Crossword;

public class WordEntry : INotifyPropertyChanged
{
    public string Word { get; set; } = "";
    public string Question { get; set; } = "";

    // Информация о размещении на поле
    public int Row { get; set; } = -1;
    public int Col { get; set; } = -1;
    public bool Horizontal { get; set; }
    public bool Placed { get; set; }

    private string _statusIcon = "⚠️";
    public string StatusIcon
    {
        get => _statusIcon;
        set { _statusIcon = value; OnPropertyChanged(); }
    }

    private string _statusText = "Не размещено";
    public string StatusText
    {
        get => _statusText;
        set { _statusText = value; OnPropertyChanged(); }
    }

    // Номер слова на поле (тот же, что в углу клетки). Пусто — слово не размещено.
    private string _displayNumber = "";
    public string DisplayNumber
    {
        get => _displayNumber;
        set { if (_displayNumber != value) { _displayNumber = value; OnPropertyChanged(); } }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    protected void OnPropertyChanged([CallerMemberName] string? p = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(p));
}