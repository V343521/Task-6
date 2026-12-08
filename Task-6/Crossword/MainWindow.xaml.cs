using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.CompilerServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace Crossword;

public partial class MainWindow : Window, INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    private bool _isPlayMode;
    public bool IsPlayMode
    {
        get => _isPlayMode;
        private set { if (_isPlayMode != value) { _isPlayMode = value; OnPropertyChanged(); } }
    }

    private readonly ObservableCollection<Cell> Cells = new();
    private readonly ObservableCollection<WordEntry> Words = new();
    private int Size = 9;
    private WordEntry? _activeWord = null;
    private (int Row, int Col)? _lastClickCell = null;

    public MainWindow()
    {
        InitializeComponent();

        GridControl.Tag = 9;
        GridControl.ItemsSource = Cells;
        WordsList.ItemsSource = Words;

        Words.CollectionChanged += (_, _) => UpdateWordListState();
        UpdateWordListState();

        Loaded += (_, _) => ResizeGrid(9);
    }

    // ---------- ВСПОМОГАТЕЛЬНОЕ ----------

    private void UpdateWordListState()
    {
        WordCountText.Text = Words.Count.ToString();
        SizeCombo.IsEnabled = Words.Count == 0;
        ClearAllButton.IsEnabled = Words.Count > 0;
        GenerateButton.IsEnabled = (ModePlay?.IsChecked != true) && Words.Count > 0;
    }

    private Cell GetCell(int r, int c) => Cells[r * Size + c];

    private void ResizeGrid(int newSize)
    {
        Size = newSize;
        GridControl.Tag = newSize;

        Cells.Clear();
        bool readOnly = ModePlay?.IsChecked != true;
        for (int r = 0; r < newSize; r++)
            for (int c = 0; c < newSize; c++)
                Cells.Add(new Cell { Row = r, Col = c, IsReadOnly = readOnly });

        StatusText.Text = $"Поле {newSize}×{newSize}";
    }

    private void ShowErrors(List<string> errors)
    {
        ErrorsList.ItemsSource = errors;
        ErrorPanel.Visibility = errors.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    // ---------- ОБРАБОТЧИКИ XAML ----------

    private void OnSizeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded) return;
        if (SizeCombo.SelectedItem is ComboBoxItem item &&
            item.Tag is string tagStr && int.TryParse(tagStr, out int n))
            ResizeGrid(n);
    }

    private void OnModeChanged(object sender, RoutedEventArgs e)
    {
        if (ModePlay == null) return;
        _activeWord = null;
        _lastClickCell = null;
        bool play = ModePlay.IsChecked == true;
        IsPlayMode = play;

        foreach (var c in Cells) c.Background = Brushes.White;

        if (play)
        {
            foreach (var c in Cells)
            {
                if (!string.IsNullOrEmpty(c.Letter)) c.Solution = c.Letter;
                c.Letter = "";
                c.LetterForeground = Brushes.Black;
                c.IsReadOnly = false;
            }
            StatusText.Text = "Режим разгадывания";
        }
        else
        {
            foreach (var c in Cells)
            {
                c.LetterForeground = Brushes.Black;
                c.IsReadOnly = true;
            }
            StatusText.Text = "Режим редактора";
        }

        GenerateButton.IsEnabled = !play && Words.Count > 0;
    }

    private void OnPlayClick(object sender, RoutedEventArgs e)
    {
        if (!Words.Any(w => w.Placed))
        {
            MessageBox.Show("Сначала сгенерируйте кроссворд.");
            return;
        }

        ModePlay.IsChecked = true;
        OnModeChanged(null, null);
        StatusText.Text = "Режим разгадывания. Вводите буквы.";
    }

    private void OnGridMouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (ModePlay.IsChecked != true) return;
        if (e.OriginalSource is not FrameworkElement fe || fe.DataContext is not Cell cell) return;

        var wordsAtCell = Words.Where(w => ContainsCell(w, cell.Row, cell.Col)).ToList();

        if (wordsAtCell.Count == 0)
        {
            _activeWord = null;
            _lastClickCell = (cell.Row, cell.Col);
            foreach (var c in Cells) c.Background = Brushes.White;
            StatusText.Text = "Клетка не принадлежит ни одному слову.";
            return;
        }

        bool sameCell = _lastClickCell == (cell.Row, cell.Col);

        if (wordsAtCell.Count == 1)
        {
            _activeWord = wordsAtCell[0];
        }
        else
        {
            // Клетка на пересечении — можно переключаться повторным кликом
            if (sameCell && _activeWord != null && wordsAtCell.Contains(_activeWord))
                _activeWord = wordsAtCell.First(w => w != _activeWord);
            else if (_activeWord != null && wordsAtCell.Contains(_activeWord))
                _activeWord = _activeWord; // оставить как есть
            else
                _activeWord = wordsAtCell[0];
        }

        _lastClickCell = (cell.Row, cell.Col);

        HighlightActiveWord();

        e.Handled = true;
        FocusCell(cell.Row, cell.Col);
    }

    // ---------- F02: словарь ----------

    private void OnAddWordClick(object sender, RoutedEventArgs e)
    {
        var dlg = new Window
        {
            Title = "Добавить слово",
            Width = 420,
            Height = 240,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this,
            ResizeMode = ResizeMode.NoResize
        };

        var sp = new StackPanel { Margin = new Thickness(14) };
        sp.Children.Add(new TextBlock { Text = "Слово:" });
        var wordBox = new TextBox { Margin = new Thickness(0, 4, 0, 10), Padding = new Thickness(4, 2, 4, 2) };
        sp.Children.Add(wordBox);

        sp.Children.Add(new TextBlock { Text = "Вопрос:" });
        var qBox = new TextBox { Margin = new Thickness(0, 4, 0, 14), Height = 60, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Padding = new Thickness(4, 2, 4, 2) };
        sp.Children.Add(qBox);

        var okBtn = new Button { Content = "Добавить", Width = 110, HorizontalAlignment = HorizontalAlignment.Right };
        sp.Children.Add(okBtn);
        dlg.Content = sp;

        okBtn.Click += (_, _) =>
        {
            var w = wordBox.Text.Trim().ToUpperInvariant();
            var q = qBox.Text.Trim();

            if (string.IsNullOrEmpty(w)) { MessageBox.Show("Пустое слово."); return; }
            if (Words.Any(x => x.Word == w)) { MessageBox.Show("Такое слово уже есть."); return; }

            Words.Add(new WordEntry { Word = w, Question = q });
            dlg.Close();
        };

        dlg.ShowDialog();
    }

    private void OnDeleteWordClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not WordEntry w) return;

        if (_activeWord == w) _activeWord = null;
        _lastClickCell = null;

        bool wasPlaced = w.Placed;
        Words.Remove(w);

        if (wasPlaced)
        {
            // Удаление размещённого слова делает раскладку невалидной — сбрасываем всё
            if (ModePlay.IsChecked == true) ModeEditor.IsChecked = true;

            foreach (var c in Cells) { c.Letter = ""; c.Solution = ""; c.Number = ""; c.Background = Brushes.White; }
            foreach (var other in Words) { other.Placed = false; other.Row = -1; other.Col = -1; other.DisplayNumber = ""; }

            UpdateWordStatuses(new List<WordEntry>());
            UpdatePlacementStatus();
            ShowErrors(new List<string>());
            StatusText.Text = $"Удалено слово «{w.Word}». Сгенерируйте кроссворд заново.";
        }
        else
        {
            UpdatePlacementStatus();
            StatusText.Text = $"Удалено слово: {w.Word}";
        }
    }

    private void OnClearAllClick(object sender, RoutedEventArgs e)
    {
        if (Words.Count == 0) return;

        if (MessageBox.Show($"Удалить все слова из списка ({Words.Count} шт.)?",
                "Подтверждение", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        if (ModePlay.IsChecked == true) ModeEditor.IsChecked = true;

        Words.Clear();
        _activeWord = null;
        _lastClickCell = null;
        foreach (var c in Cells) { c.Letter = ""; c.Solution = ""; c.Number = ""; c.Background = Brushes.White; }

        ShowErrors(new List<string>());
        UpdatePlacementStatus();
        StatusText.Text = "Список слов очищен";
    }

    private void OnImportClick(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Filter = "Текст (*.txt)|*.txt|Все файлы (*.*)|*.*" };
        if (dlg.ShowDialog() != true) return;

        int added = 0, skipped = 0;
        foreach (var raw in File.ReadAllLines(dlg.FileName))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;

            int sep = line.IndexOfAny(new[] { '\t', '|', '—', '–', ':' });
            if (sep < 0) sep = line.IndexOf(" - ", StringComparison.Ordinal);

            string w, q;
            if (sep < 0) { w = line; q = ""; }
            else { w = line[..sep].Trim(); q = line[(sep + 1)..].Trim().TrimStart('-', '—', '–', ':', '|').Trim(); }

            w = w.ToUpperInvariant();
            if (string.IsNullOrEmpty(w) || Words.Any(x => x.Word == w))
            { skipped++; continue; }

            Words.Add(new WordEntry { Word = w, Question = q });
            added++;
        }

        StatusText.Text = $"Импорт: добавлено {added}, пропущено {skipped}";
    }

    // ---------- F03/F05: Проверить ----------

    private void OnCheckClick(object sender, RoutedEventArgs e)
    {
        if (ModePlay.IsChecked == true) CheckInPlay();
        else CheckInEditor();
    }

    private void CheckInEditor()
    {
        var errors = new List<string>();

        foreach (var w in Words.Where(x => x.Placed))
        {
            for (int i = 0; i < w.Word.Length; i++)
            {
                int r = w.Horizontal ? w.Row : w.Row + i;
                int c = w.Horizontal ? w.Col + i : w.Col;

                if (r < 0 || c < 0 || r >= Size || c >= Size)
                { errors.Add($"«{w.Word}» выходит за границы поля."); break; }

                var cell = GetCell(r, c);
                if (cell.Letter != w.Word[i].ToString())
                    errors.Add($"«{w.Word}»: клетка ({r + 1},{c + 1}) — «{cell.Letter}», ожидалось «{w.Word[i]}».");
            }
        }

        var cellsInWords = new HashSet<(int, int)>();
        foreach (var w in Words.Where(x => x.Placed))
        {
            for (int i = 0; i < w.Word.Length; i++)
            {
                int r = w.Horizontal ? w.Row : w.Row + i;
                int c = w.Horizontal ? w.Col + i : w.Col;
                cellsInWords.Add((r, c));
            }
        }

        for (int r = 0; r < Size; r++)
        {
            for (int c = 0; c < Size; c++)
            {
                if (!string.IsNullOrEmpty(GetCell(r, c).Letter) && !cellsInWords.Contains((r, c)))
                {
                    errors.Add($"Клетка ({r + 1},{c + 1}) содержит букву, но не принадлежит ни одному слову.");
                }
            }
        }

        ShowErrors(errors);
        StatusText.Text = errors.Count == 0 ? "Проверка пройдена" : $"Найдено ошибок: {errors.Count}";
    }

    private void CheckInPlay()
    {
        int correct = 0, wrong = 0, blank = 0;
        foreach (var c in Cells)
        {
            if (string.IsNullOrEmpty(c.Letter)) { c.LetterForeground = Brushes.Black; blank++; continue; }
            if (c.Letter == c.Solution) { c.LetterForeground = Brushes.Green; correct++; }
            else { c.LetterForeground = Brushes.Red; wrong++; }
        }
        ShowErrors(new List<string>());
        StatusText.Text = $"Верно: {correct}, неверно: {wrong}, пусто: {blank}";
    }

    // ---------- F04: генерация ----------

    private void OnGenerateClick(object sender, RoutedEventArgs e)
    {
        if (Words.Count == 0) { MessageBox.Show("Сначала добавьте слова."); return; }

        foreach (var c in Cells) { c.Letter = ""; c.Solution = ""; c.Number = ""; }
        foreach (var w in Words) { w.Placed = false; w.Row = -1; w.Col = -1; w.DisplayNumber = ""; }

        var placed = new List<WordEntry>();
        var words = Words.OrderByDescending(w => w.Word.Length).ToList();

        var first = words[0];
        if (first.Word.Length <= Size)
        {
            int r0 = Size / 2;
            int c0 = Math.Max(0, (Size - first.Word.Length) / 2);
            PlaceWord(first, r0, c0, true);
            placed.Add(first);
        }
        first.Placed = placed.Contains(first);

        foreach (var w in words.Skip(1))
            if (TryPlaceWord(w, placed)) placed.Add(w);

        _activeWord = null;
        _lastClickCell = null;

        NumberWords(placed);
        UpdateWordStatuses(placed);
        UpdatePlacementStatus();

        StatusText.Text = $"Размещено {placed.Count} из {Words.Count}";
    }

    private bool TryPlaceWord(WordEntry word, List<WordEntry> placed)
    {
        if (word.Word.Length > Size) return false;

        foreach (var p in placed)
        {
            for (int i = 0; i < p.Word.Length; i++)
                for (int j = 0; j < word.Word.Length; j++)
                {
                    if (p.Word[i] != word.Word[j]) continue;

                    int row, col;
                    bool horiz = !p.Horizontal;

                    if (horiz) { row = p.Row + i; col = p.Col - j; }
                    else { row = p.Row - j; col = p.Col + i; }

                    if (!CanPlace(word.Word, row, col, horiz)) continue;

                    PlaceWord(word, row, col, horiz);
                    return true;
                }
        }
        return false;
    }

    private void OnCellTextChanged(object sender, TextChangedEventArgs e)
    {
        if (ModePlay.IsChecked != true) return;
        if (sender is not TextBox tb || tb.DataContext is not Cell cell) return;
        if (string.IsNullOrEmpty(tb.Text)) return; // стёрли — обрабатывается в PreviewKeyDown
        if (_activeWord == null || !_activeWord.Placed || !Words.Contains(_activeWord)) return;
        if (!ContainsCell(_activeWord, cell.Row, cell.Col)) return;

        int idx = GetCellIndexInWord(_activeWord, cell.Row, cell.Col);
        int nextIdx = idx + 1;
        if (nextIdx < _activeWord.Word.Length)
        {
            int nextR = _activeWord.Horizontal ? _activeWord.Row : _activeWord.Row + nextIdx;
            int nextC = _activeWord.Horizontal ? _activeWord.Col + nextIdx : _activeWord.Col;
            FocusCell(nextR, nextC);
        }
    }

    private void OnCellPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (ModePlay.IsChecked != true) return;
        if (sender is not TextBox tb || tb.DataContext is not Cell cell) return;
        if (_activeWord == null || !_activeWord.Placed || !Words.Contains(_activeWord)) return;
        if (!ContainsCell(_activeWord, cell.Row, cell.Col)) return;

        if (e.Key == System.Windows.Input.Key.Back)
        {
            e.Handled = true;

            // Стереть текущую, если в ней есть буква
            if (!string.IsNullOrEmpty(cell.Letter))
                cell.Letter = "";

            // И уйти на предыдущую клетку в слове
            int idx = GetCellIndexInWord(_activeWord, cell.Row, cell.Col);
            if (idx > 0)
            {
                int prevIdx = idx - 1;
                int prevR = _activeWord.Horizontal ? _activeWord.Row : _activeWord.Row + prevIdx;
                int prevC = _activeWord.Horizontal ? _activeWord.Col + prevIdx : _activeWord.Col;
                FocusCell(prevR, prevC);
            }
        }
        else if (e.Key == System.Windows.Input.Key.Delete)
        {
            e.Handled = true;
            cell.Letter = "";
        }
    }

    private void HighlightActiveWord()
    {
        foreach (var c in Cells) c.Background = Brushes.White;
        if (_activeWord == null) return;

        for (int i = 0; i < _activeWord.Word.Length; i++)
        {
            int r = _activeWord.Horizontal ? _activeWord.Row : _activeWord.Row + i;
            int c = _activeWord.Horizontal ? _activeWord.Col + i : _activeWord.Col;
            GetCell(r, c).Background = Brushes.LightBlue;
        }
        StatusText.Text = $"Слово: {_activeWord.Question} ({_activeWord.Word.Length} букв)";
    }

    private void FocusCell(int row, int col)
    {
        var target = GetCell(row, col);
        var container = GridControl.ItemContainerGenerator.ContainerFromItem(target) as ContentPresenter;
        if (container == null) return;
        var tb = FindVisualChild<TextBox>(container);
        if (tb != null)
        {
            tb.Focus();
            tb.SelectAll();
        }
    }

    private static bool ContainsCell(WordEntry w, int row, int col)
    {
        if (!w.Placed) return false;
        return w.Horizontal
            ? w.Row == row && col >= w.Col && col < w.Col + w.Word.Length
            : w.Col == col && row >= w.Row && row < w.Row + w.Word.Length;
    }

    private static int GetCellIndexInWord(WordEntry w, int row, int col)
        => w.Horizontal ? col - w.Col : row - w.Row;

    private static T? FindVisualChild<T>(DependencyObject parent) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T t) return t;
            var deeper = FindVisualChild<T>(child);
            if (deeper != null) return deeper;
        }
        return null;
    }

    private bool CanPlace(string word, int row, int col, bool horiz)
    {
        // Проверка выхода за границы
        if (row < 0 || col < 0) return false;
        if (horiz && col + word.Length > Size) return false;
        if (!horiz && row + word.Length > Size) return false;

        // Проверка клеток перед началом и после конца слова
        if (horiz)
        {
            if (col > 0 && GetCell(row, col - 1).Letter != "") return false;
            if (col + word.Length < Size && GetCell(row, col + word.Length).Letter != "") return false;
        }
        else
        {
            if (row > 0 && GetCell(row - 1, col).Letter != "") return false;
            if (row + word.Length < Size && GetCell(row + word.Length, col).Letter != "") return false;
        }

        // Проверка каждой клетки слова
        for (int i = 0; i < word.Length; i++)
        {
            int r = horiz ? row : row + i;
            int c = horiz ? col + i : col;
            var cell = GetCell(r, c);

            if (cell.Letter != "")
            {
                // Если клетка занята, буквы должны совпадать (это пересечение)
                if (cell.Letter != word[i].ToString()) return false;
            }
            else
            {
                // Если клетка пуста, проверяем, чтобы не было касаний с других сторон
                if (horiz)
                {
                    if (r > 0 && GetCell(r - 1, c).Letter != "") return false; // Слово сверху
                    if (r < Size - 1 && GetCell(r + 1, c).Letter != "") return false; // Слово снизу
                }
                else
                {
                    if (c > 0 && GetCell(r, c - 1).Letter != "") return false; // Слово слева
                    if (c < Size - 1 && GetCell(r, c + 1).Letter != "") return false; // Слово справа
                }
            }
        }
        return true;
    }

    private void PlaceWord(WordEntry w, int row, int col, bool horiz)
    {
        w.Row = row; w.Col = col; w.Horizontal = horiz; w.Placed = true;
        for (int i = 0; i < w.Word.Length; i++)
        {
            int r = horiz ? row : row + i;
            int c = horiz ? col + i : col;
            var cell = GetCell(r, c);
            cell.Letter = w.Word[i].ToString();
            cell.Solution = w.Word[i].ToString();
        }
    }

    private void NumberWords(List<WordEntry> placed)
    {
        foreach (var c in Cells) c.Number = "";
        foreach (var w in Words) w.DisplayNumber = "";

        int next = 1;
        foreach (var w in placed.OrderBy(p => p.Row).ThenBy(p => p.Col))
        {
            var cell = GetCell(w.Row, w.Col);
            if (string.IsNullOrEmpty(cell.Number))
            {
                cell.Number = next.ToString();
                next++;
            }
            w.DisplayNumber = cell.Number;
        }
    }

    private void UpdateWordStatuses(List<WordEntry> placed)
    {
        foreach (var w in Words)
        {
            if (w.Placed)
            {
                w.StatusIcon = "✅";
                w.StatusText = $"Размещено ({w.Row + 1},{w.Col + 1}){(w.Horizontal ? " →" : " ↓")}";
            }
            else
            {
                w.StatusIcon = "⚠️";
                w.StatusText = "Не размещено";
            }
        }
    }

    private void UpdatePlacementStatus()
    {
        int p = Words.Count(w => w.Placed);
        PlacementStatus.Text = $"Размещено: {p} из {Words.Count}";
    }

    // ---------- F06: сохранение / экспорт ----------

    // Сохраняем в txt-формат, совместимый с OnImportClick: «СЛОВО<TAB>Вопрос»
    private void OnSaveClick(object sender, RoutedEventArgs e)
    {
        if (Words.Count == 0)
        {
            MessageBox.Show("Список слов пуст — нечего сохранять.");
            return;
        }

        var dlg = new SaveFileDialog
        {
            Filter = "Текст (*.txt)|*.txt|Все файлы (*.*)|*.*",
            FileName = $"{ProjectNameBox.Text}.txt"
        };
        if (dlg.ShowDialog() != true) return;

        var sb = new StringBuilder();
        foreach (var w in Words)
            sb.AppendLine($"{w.Word}\t{w.Question}");

        File.WriteAllText(dlg.FileName, sb.ToString(), Encoding.UTF8);
        StatusText.Text = "Сохранено: " + Path.GetFileName(dlg.FileName) + " (файл подходит для импорта)";
    }

    private void OnExportPng(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog { Filter = "PNG (*.png)|*.png" };
        if (dlg.ShowDialog() != true) return;

        GridControl.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        GridControl.Arrange(new Rect(GridControl.DesiredSize));
        GridControl.UpdateLayout();

        var rtbGrid = new RenderTargetBitmap(
            (int)Math.Max(1, GridControl.ActualWidth) * 2,
            (int)Math.Max(1, GridControl.ActualHeight) * 2,
            192, 192, PixelFormats.Pbgra32);
        rtbGrid.Render(GridControl);

        var stack = new StackPanel { Background = Brushes.White };
        stack.Children.Add(new Border
        {
            Padding = new Thickness(20),
            Child = new Image { Source = rtbGrid, Width = GridControl.ActualWidth * 2, Height = GridControl.ActualHeight * 2 }
        });
        stack.Children.Add(new TextBlock
        {
            Text = BuildQuestionsText(withAnswers: false),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(20, 0, 20, 20),
            FontSize = 14
        });

        stack.Measure(new Size(1200, double.PositiveInfinity));
        stack.Arrange(new Rect(stack.DesiredSize));
        stack.UpdateLayout();

        var rtb = new RenderTargetBitmap(
            (int)Math.Max(1, stack.ActualWidth), (int)Math.Max(1, stack.ActualHeight),
            96, 96, PixelFormats.Pbgra32);
        rtb.Render(stack);

        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(rtb));
        using var fs = File.Create(dlg.FileName);
        enc.Save(fs);

        StatusText.Text = "PNG сохранён (без ответов)";
    }

    private void OnExportHtml(object sender, RoutedEventArgs e)
        => ExportHtml(withAnswers: false);

    private void OnExportKey(object sender, RoutedEventArgs e)
        => ExportHtml(withAnswers: true);

    private void ExportHtml(bool withAnswers)
    {
        var dlg = new SaveFileDialog { Filter = "HTML (*.html)|*.html", FileName = $"{ProjectNameBox.Text}.html" };
        if (dlg.ShowDialog() != true) return;
        File.WriteAllText(dlg.FileName, BuildHtml(withAnswers), Encoding.UTF8);
        StatusText.Text = withAnswers ? "HTML с ответами сохранён" : "HTML без ответов сохранён";
    }

    private string BuildQuestionsText(bool withAnswers)
    {
        var sb = new StringBuilder();
        sb.AppendLine(ProjectNameBox.Text);
        sb.AppendLine();

        var horiz = Words.Where(w => w.Placed && w.Horizontal)
                         .OrderBy(w => GetCell(w.Row, w.Col).Number).ToList();
        var vert = Words.Where(w => w.Placed && !w.Horizontal)
                        .OrderBy(w => GetCell(w.Row, w.Col).Number).ToList();

        sb.AppendLine("По горизонтали:");
        foreach (var w in horiz)
            sb.AppendLine($"  {GetCell(w.Row, w.Col).Number}. {w.Question} ({w.Word.Length}){(withAnswers ? " — " + w.Word : "")}");
        sb.AppendLine();
        sb.AppendLine("По вертикали:");
        foreach (var w in vert)
            sb.AppendLine($"  {GetCell(w.Row, w.Col).Number}. {w.Question} ({w.Word.Length}){(withAnswers ? " — " + w.Word : "")}");
        return sb.ToString();
    }

    private string BuildHtml(bool withAnswers)
    {
        var sb = new StringBuilder();
        sb.Append("<!DOCTYPE html><html><head><meta charset='utf-8'><title>")
          .Append(WebUtility.HtmlEncode(ProjectNameBox.Text))
          .Append("</title><style>")
          .Append("body{font-family:Arial,sans-serif;margin:24px;color:#222;}")
          .Append("h1{font-size:22px;}")
          .Append("table.cross{border-collapse:collapse;margin:16px 0 24px;}")
          .Append("table.cross td{border:1px solid #333;width:38px;height:38px;text-align:center;font-size:18px;font-weight:bold;position:relative;}")
          .Append("td .num{position:absolute;top:0;left:3px;font-size:9px;font-weight:normal;color:#555;}")
          .Append("h2{font-size:16px;margin:16px 0 6px;}")
          .Append("ol{margin:0 0 12px 20px;padding:0;}")
          .Append("li{margin:4px 0;}")
          .Append("</style></head><body>");
        sb.Append("<h1>").Append(WebUtility.HtmlEncode(ProjectNameBox.Text)).Append("</h1>");

        sb.Append("<table class='cross'>");
        for (int r = 0; r < Size; r++)
        {
            sb.Append("<tr>");
            for (int c = 0; c < Size; c++)
            {
                var cell = GetCell(r, c);
                sb.Append("<td>");
                if (!string.IsNullOrEmpty(cell.Number))
                    sb.Append("<span class='num'>").Append(cell.Number).Append("</span>");
                if (withAnswers) sb.Append(WebUtility.HtmlEncode(cell.Solution));
                sb.Append("</td>");
            }
            sb.Append("</tr>");
        }
        sb.Append("</table>");

        var horiz = Words.Where(w => w.Placed && w.Horizontal)
                         .OrderBy(w => GetCell(w.Row, w.Col).Number).ToList();
        var vert = Words.Where(w => w.Placed && !w.Horizontal)
                        .OrderBy(w => GetCell(w.Row, w.Col).Number).ToList();

        sb.Append("<h2>По горизонтали:</h2><ol>");
        foreach (var w in horiz)
            sb.Append("<li>").Append(WebUtility.HtmlEncode(w.Question)).Append(" (").Append(w.Word.Length).Append(")</li>");
        sb.Append("</ol>");

        sb.Append("<h2>По вертикали:</h2><ol>");
        foreach (var w in vert)
            sb.Append("<li>").Append(WebUtility.HtmlEncode(w.Question)).Append(" (").Append(w.Word.Length).Append(")</li>");
        sb.Append("</ol>");

        sb.Append("</body></html>");
        return sb.ToString();
    }
}