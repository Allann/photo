using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Photo.Desktop.Infrastructure;
using Photo.Desktop.Services;

namespace Photo.Desktop.ViewModels.Panels;

/// <summary>One heatmap cell (a month in the monthly view, a day in the daily view).</summary>
public sealed partial class HeatCell : ObservableObject
{
    public int Year { get; init; }
    public int Month { get; init; }
    public int Day { get; init; }
    public long Count { get; init; }
    /// <summary>0 = empty, 1–4 intensity.</summary>
    public int Level { get; init; }
    public bool IsBlank { get; init; }
    public bool IsCurrent { get; init; }
    public bool IsWeekend { get; init; }
    [ObservableProperty] public partial bool IsSelected { get; set; }
    public string Text => Count <= 0 ? "" : Day > 0 ? (Count < 1000 ? Count.ToString() : "999+") : (Count < 10000 ? Count.ToString() : "9k+");
    public Action<HeatCell>? OnClick { get; init; }
    public bool IsL1 => Level == 1;
    public bool IsL2 => Level == 2;
    public bool IsL3 => Level == 3;
    public bool IsL4 => Level == 4;
    public bool IsEmptyCell => !IsBlank && Count <= 0;

    [RelayCommand]
    void Click()
    {
        if (Count > 0) OnClick?.Invoke(this);
    }
}

/// <summary>A year (monthly view) or month (daily view) heatmap card.</summary>
public sealed partial class HeatCard : ObservableObject
{
    public int Year { get; init; }
    public int Month { get; init; }
    public string Title { get; init; } = "";
    public List<string> Weekdays { get; init; } = [];
    public List<HeatCell> Cells { get; init; } = [];
    [ObservableProperty] public partial bool IsSelected { get; set; }
    public Action<HeatCard>? OnClick { get; init; }
    public bool IsDaily => Month > 0;
    public int Columns => IsDaily ? 7 : 6;

    [RelayCommand]
    void Click() => OnClick?.Invoke(this);
}

/// <summary>Calendar panel (Calendar.vue): years tree, monthly and daily heatmaps.</summary>
public sealed partial class CalendarPanelViewModel : PanelViewModel
{
    // year → month → (day, count)
    Dictionary<int, Dictionary<int, List<(int Day, long Count)>>> _dates = new();
    readonly HashSet<int> _expandedYears = [];
    readonly HashSet<(int, int)> _expandedMonths = [];
    int _request;

    public ObservableCollection<SidebarNode> Rows { get; } = [];
    public ObservableCollection<HeatCard> Cards { get; } = [];

    [ObservableProperty] public partial bool IsEmpty { get; set; }

    public string View => Settings.Calendar.View is "months" or "days" ? Settings.Calendar.View : "years";
    public bool IsYearsView => View == "years";
    public bool IsCardsView => View != "years";
    public bool IsMonthsView => View == "months";
    public bool IsDaysView => View == "days";

    public CalendarPanelViewModel()
    {
        Settings.Calendar.PropertyChanged += (_, _) => RebuildAll();
        Settings.Settings.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(GeneralSettings.CalendarSort)) _ = Load();
        };
    }

    public override void OnActivated() => _ = Load();

    [RelayCommand]
    void SetView(string view)
    {
        if (view == View) return;
        var cal = State.Calendar;
        if (view == "months")
        {
            cal.Date = -1;
        }
        else if (view == "days" && cal.Month == -1 && cal.Year is { } year && _dates.TryGetValue(year, out var months) && months.Count > 0)
        {
            cal.Month = Settings.Settings.CalendarSort % 2 == 0 ? months.Keys.Min() : months.Keys.Max();
        }
        Settings.Calendar.View = view;
        Activate();
    }

    async Task Load()
    {
        int request = ++_request;
        IsLoading = true;
        long sort = Settings.Settings.CalendarSort;
        var dates = await Task.Run(() => { try { return AFile.GetTakenDates(sort); } catch { return []; } });
        if (request != _request) return;
        var result = new Dictionary<int, Dictionary<int, List<(int, long)>>>();
        foreach (var (date, count) in dates)
        {
            var parts = date.Split('-');
            if (parts.Length < 3 || !int.TryParse(parts[0], out var y) || !int.TryParse(parts[1], out var m) || !int.TryParse(parts[2], out var d)) continue;
            if (y <= 0 || m <= 0 || d <= 0) continue;
            if (!result.TryGetValue(y, out var months)) result[y] = months = new();
            if (!months.TryGetValue(m, out var days)) months[m] = days = [];
            days.Add((d, count));
        }
        _dates = result;
        IsEmpty = result.Count == 0;
        ValidateSelection();
        ExpandSelected();
        RebuildAll();
        IsLoading = false;
    }

    void ValidateSelection()
    {
        var cal = State.Calendar;
        if (cal.Year is not { } year) return;
        bool visible = _dates.TryGetValue(year, out var months)
                       && (cal.Month == -1 || (cal.Month is { } m && months.TryGetValue(m, out var days)
                                               && (cal.Date == -1 || days.Any(d => d.Day == cal.Date))));
        if (!visible)
        {
            cal.Year = cal.Month = cal.Date = null;
            LibrarySession.Current.Save();
        }
    }

    void ExpandSelected()
    {
        var cal = State.Calendar;
        if (cal.Year is not { } year || !_dates.ContainsKey(year)) return;
        _expandedYears.Add(year);
        if (cal.Month is { } month && month > 0 && _dates[year].ContainsKey(month)) _expandedMonths.Add((year, month));
    }

    bool Ascending => Settings.Settings.CalendarSort % 2 == 0;

    IEnumerable<int> SortedYears => Ascending ? _dates.Keys.OrderBy(y => y) : _dates.Keys.OrderByDescending(y => y);

    IEnumerable<int> SortedMonths(int year) => Ascending ? _dates[year].Keys.OrderBy(m => m) : _dates[year].Keys.OrderByDescending(m => m);

    void RebuildAll()
    {
        OnPropertyChanged(nameof(View));
        OnPropertyChanged(nameof(IsYearsView));
        OnPropertyChanged(nameof(IsCardsView));
        OnPropertyChanged(nameof(IsMonthsView));
        OnPropertyChanged(nameof(IsDaysView));
        if (IsYearsView) RebuildTree();
        else RebuildCards();
    }

    void RebuildTree()
    {
        var cal = State.Calendar;
        var roots = new List<SidebarNode>();
        foreach (var year in SortedYears)
        {
            long yearCount = _dates[year].Values.Sum(d => d.Sum(x => x.Count));
            var yearNode = new SidebarNode
            {
                Key = $"{year}",
                Label = Fmt.Date(year, 1, 1, L.Get("format.year")),
                Count = yearCount,
                Expandable = true,
                IsExpanded = _expandedYears.Contains(year),
                IsSelected = cal.Year == year && cal.Month == -1,
                OnClick = _ => Select(year, -1, -1),
            };
            foreach (var month in SortedMonths(year))
            {
                var days = Ascending ? _dates[year][month].OrderBy(d => d.Day) : _dates[year][month].OrderByDescending(d => d.Day);
                var monthNode = new SidebarNode
                {
                    Key = $"{year}-{month}",
                    Label = MonthName(month),
                    Count = _dates[year][month].Sum(d => d.Count),
                    Level = 1,
                    Expandable = true,
                    IsExpanded = _expandedMonths.Contains((year, month)),
                    IsSelected = cal.Year == year && cal.Month == month && cal.Date == -1,
                    OnClick = _ => Select(year, month, -1),
                };
                foreach (var (day, count) in days)
                {
                    monthNode.Children.Add(new SidebarNode
                    {
                        Key = $"{year}-{month}-{day}",
                        Label = day.ToString(),
                        Icon = "calendar-day",
                        Count = count,
                        Level = 2,
                        IsSelected = cal.Year == year && cal.Month == month && cal.Date == day,
                        OnClick = _ => Select(year, month, day),
                    });
                }
                monthNode.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName != nameof(SidebarNode.IsExpanded)) return;
                    if (monthNode.IsExpanded) _expandedMonths.Add((year, month)); else _expandedMonths.Remove((year, month));
                    NodeList.Rebuild(Rows, _treeRoots);
                };
                yearNode.Children.Add(monthNode);
            }
            yearNode.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName != nameof(SidebarNode.IsExpanded)) return;
                if (yearNode.IsExpanded) _expandedYears.Add(year); else _expandedYears.Remove(year);
                NodeList.Rebuild(Rows, _treeRoots);
            };
            roots.Add(yearNode);
        }
        _treeRoots = roots;
        NodeList.Rebuild(Rows, roots);
    }

    List<SidebarNode> _treeRoots = [];

    string MonthName(int month)
    {
        var longNames = L.Array("calendar.months_long");
        if (month - 1 < longNames.Count) return longNames[month - 1];
        var names = L.Array("calendar.months");
        return month - 1 < names.Count ? names[month - 1] : month.ToString();
    }

    static int[]? Thresholds(IEnumerable<long> values)
    {
        var sorted = values.Where(v => v > 0).OrderBy(v => v).ToList();
        if (sorted.Count < 4) return null;
        long P(double ratio) => sorted[(int)Math.Ceiling(sorted.Count * ratio) - 1];
        var t = new[] { P(0.5), P(0.75), P(0.95) };
        return t[0] < t[1] && t[1] < t[2] ? t.Select(v => (int)v).ToArray() : null;
    }

    static int HeatLevel(long count, int[]? thresholds, bool daily)
    {
        if (count == 0) return 0;
        if (thresholds is not null)
        {
            if (count < thresholds[0]) return 1;
            if (count < thresholds[1]) return 2;
            if (count < thresholds[2]) return 3;
            return 4;
        }
        if (daily) return count < 10 ? 1 : count < 100 ? 2 : 4;
        return count < 100 ? 1 : count < 1000 ? 2 : 4;
    }

    void RebuildCards()
    {
        Cards.Clear();
        var cal = State.Calendar;
        var today = DateTime.Today;
        if (View == "months")
        {
            var thresholds = Thresholds(_dates.Values.SelectMany(m => m.Values.Select(d => d.Sum(x => x.Count))));
            foreach (var year in SortedYears)
            {
                var cells = new List<HeatCell>();
                for (int m = 1; m <= 12; m++)
                {
                    long count = _dates[year].TryGetValue(m, out var days) ? days.Sum(d => d.Count) : 0;
                    cells.Add(new HeatCell
                    {
                        Year = year,
                        Month = m,
                        Count = count,
                        Level = HeatLevel(count, thresholds, false),
                        IsCurrent = year == today.Year && m == today.Month,
                        IsSelected = cal.Year == year && cal.Month == m,
                        OnClick = c => Select(c.Year, c.Month, -1),
                    });
                }
                Cards.Add(new HeatCard
                {
                    Year = year,
                    Title = Fmt.Date(year, 1, 1, L.Get("format.year")),
                    Cells = cells,
                    IsSelected = cal.Year == year && cal.Month == -1,
                    OnClick = c => Select(c.Year, -1, -1),
                });
            }
        }
        else
        {
            var thresholds = Thresholds(_dates.Values.SelectMany(m => m.Values.SelectMany(d => d.Select(x => x.Count))));
            var weekdays = L.Array("calendar.weekdays");
            if (weekdays.Count != 7) weekdays = ["Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat"];
            foreach (var year in SortedYears)
            {
                foreach (var month in SortedMonths(year))
                {
                    var counts = _dates[year][month].ToDictionary(d => d.Day, d => d.Count);
                    var cells = new List<HeatCell>();
                    int blanks = (int)new DateTime(year, month, 1).DayOfWeek;
                    for (int i = 0; i < blanks; i++) cells.Add(new HeatCell { IsBlank = true });
                    int daysInMonth = DateTime.DaysInMonth(year, month);
                    for (int d = 1; d <= daysInMonth; d++)
                    {
                        long count = counts.GetValueOrDefault(d);
                        var dow = new DateTime(year, month, d).DayOfWeek;
                        cells.Add(new HeatCell
                        {
                            Year = year,
                            Month = month,
                            Day = d,
                            Count = count,
                            Level = HeatLevel(count, thresholds, true),
                            IsWeekend = dow is DayOfWeek.Saturday or DayOfWeek.Sunday,
                            IsCurrent = new DateTime(year, month, d) == today,
                            IsSelected = cal.Year == year && cal.Month == month && cal.Date == d,
                            OnClick = c => Select(c.Year, c.Month, c.Day),
                        });
                    }
                    Cards.Add(new HeatCard
                    {
                        Year = year,
                        Month = month,
                        Title = Fmt.Date(year, month, 1, L.Get("format.month")),
                        Weekdays = weekdays.ToList(),
                        Cells = cells,
                        IsSelected = cal.Year == year && cal.Month == month && cal.Date == -1,
                        OnClick = c => Select(c.Year, c.Month, -1),
                    });
                }
            }
        }
    }

    void Select(int year, int month, int day)
    {
        var cal = State.Calendar;
        cal.Year = year;
        cal.Month = month;
        cal.Date = day;
        if (month == -1) _expandedYears.Add(year);
        else if (day == -1) _expandedMonths.Add((year, month));
        RebuildAll();
        Activate();
    }
}
