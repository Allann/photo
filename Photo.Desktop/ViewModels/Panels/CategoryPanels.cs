using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Photo.Desktop.Infrastructure;
using Photo.Desktop.Services;

namespace Photo.Desktop.ViewModels.Panels;

/// <summary>Locations panel (Location.vue): admin1 regions with place names.</summary>
public sealed partial class LocationPanelViewModel : PanelViewModel
{
    List<SidebarNode> _roots = [];
    int _request;

    public ObservableCollection<SidebarNode> Rows { get; } = [];
    [ObservableProperty] public partial int Total { get; set; }
    [ObservableProperty] public partial bool IsEmpty { get; set; }

    public LocationPanelViewModel()
    {
        Settings.Settings.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(GeneralSettings.CategorySort)) _ = Load();
        };
    }

    public override void OnActivated() => _ = Load();

    async Task Load()
    {
        int request = ++_request;
        IsLoading = true;
        long sort = Settings.Settings.CategorySort;
        var locations = await Task.Run(() => { try { return ALocation.GetFromDb(sort); } catch { return []; } });
        if (request != _request) return;
        var loc = State.Location;
        var matched = locations.FirstOrDefault(l => l.Admin1 == loc.Admin1 && l.Cc == (loc.Cc ?? ""));
        if (loc.Admin1 is not null && matched is null)
        {
            loc.Cc = loc.Admin1 = loc.Name = null;
            LibrarySession.Current.Save();
        }
        else if (matched is not null && loc.Name is not null && !matched.Names.Contains(loc.Name))
        {
            loc.Name = null;
        }
        var roots = new List<SidebarNode>();
        foreach (var location in locations)
        {
            var root = new SidebarNode
            {
                Key = $"{location.Cc}|{location.Admin1}",
                Label = location.Admin1 + (string.IsNullOrEmpty(location.Cc) ? "" : ", " + Fmt.CountryName(location.Cc)),
                Count = location.Counts.Sum(),
                Expandable = true,
                IsExpanded = location == matched,
                IsSelected = location == matched && loc.Name is null,
                Tag = location,
                OnClick = n => SelectAdmin1((ALocation)n.Tag!, n),
            };
            for (int i = 0; i < location.Names.Count; i++)
            {
                var name = location.Names[i];
                root.Children.Add(new SidebarNode
                {
                    Key = name,
                    Label = name,
                    Icon = "map-pin",
                    Count = location.Counts[i],
                    Level = 1,
                    IsSelected = location == matched && loc.Name == name,
                    OnClick = n => SelectName(location, name),
                });
            }
            root.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(SidebarNode.IsExpanded)) NodeList.Rebuild(Rows, _roots); };
            roots.Add(root);
        }
        _roots = roots;
        Total = roots.Count;
        IsEmpty = roots.Count == 0;
        NodeList.Rebuild(Rows, roots);
        IsLoading = false;
    }

    void UpdateSelection()
    {
        var loc = State.Location;
        foreach (var root in _roots)
        {
            var l = (ALocation)root.Tag!;
            bool match = l.Admin1 == loc.Admin1 && l.Cc == (loc.Cc ?? "");
            root.IsSelected = match && loc.Name is null;
            foreach (var child in root.Children) child.IsSelected = match && loc.Name == child.Key;
        }
    }

    void SelectAdmin1(ALocation location, SidebarNode node)
    {
        State.Location.Cc = location.Cc;
        State.Location.Admin1 = location.Admin1;
        State.Location.Name = null;
        node.IsExpanded = true;
        UpdateSelection();
        Activate();
    }

    void SelectName(ALocation location, string name)
    {
        State.Location.Cc = location.Cc;
        State.Location.Admin1 = location.Admin1;
        State.Location.Name = name;
        UpdateSelection();
        Activate();
    }
}

/// <summary>Cameras panel (Camera.vue): camera and lens tabs, make → model.</summary>
public sealed partial class CameraPanelViewModel : PanelViewModel
{
    List<ACamera> _cameras = [], _lenses = [];
    List<SidebarNode> _roots = [];
    int _request;

    public ObservableCollection<SidebarNode> Rows { get; } = [];
    [ObservableProperty] public partial int CameraCount { get; set; }
    [ObservableProperty] public partial int LensCount { get; set; }
    [ObservableProperty] public partial bool IsEmpty { get; set; }

    public bool IsCameraTab => Settings.Camera.IsCamera;
    public bool IsLensTab => !Settings.Camera.IsCamera;
    public string CameraTabLabel => $"{L.Get("menu.camera_panel.camera_title")} ({Fmt.Number(CameraCount)})";
    public string LensTabLabel => $"{L.Get("menu.camera_panel.lens_title")} ({Fmt.Number(LensCount)})";

    public CameraPanelViewModel()
    {
        Settings.Settings.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(GeneralSettings.CategorySort)) _ = Load();
        };
    }

    public override void OnActivated() => _ = Load();

    [RelayCommand]
    void SetTab(string tab)
    {
        bool camera = tab == "camera";
        if (Settings.Camera.IsCamera == camera) return;
        Settings.Camera.IsCamera = camera;
        OnPropertyChanged(nameof(IsCameraTab));
        OnPropertyChanged(nameof(IsLensTab));
        BuildRows();
        Activate();
    }

    async Task Load()
    {
        int request = ++_request;
        IsLoading = true;
        long sort = Settings.Settings.CategorySort;
        var (cameras, lenses) = await Task.Run(() =>
        {
            try { return (ACamera.GetFromDb(sort), ACamera.GetLensesFromDb(sort)); }
            catch { return (new List<ACamera>(), new List<ACamera>()); }
        });
        if (request != _request) return;
        _cameras = cameras;
        _lenses = lenses;
        CameraCount = cameras.Count;
        LensCount = lenses.Count;
        OnPropertyChanged(nameof(CameraTabLabel));
        OnPropertyChanged(nameof(LensTabLabel));
        Validate();
        BuildRows();
        IsLoading = false;
    }

    void Validate()
    {
        var c = State.Camera;
        if (c.Make is not null && _cameras.All(x => x.Make != c.Make)) c.Make = c.Model = null;
        else if (c.Model is not null && _cameras.FirstOrDefault(x => x.Make == c.Make) is { } cam && !cam.Models.Contains(c.Model)) c.Model = null;
        if (c.LensMake is not null && _lenses.All(x => x.Make != c.LensMake)) c.LensMake = c.LensModel = null;
        else if (c.LensModel is not null && _lenses.FirstOrDefault(x => x.Make == c.LensMake) is { } lens && !lens.Models.Contains(c.LensModel)) c.LensModel = null;
        if (_lenses.Count == 0 && !Settings.Camera.IsCamera) Settings.Camera.IsCamera = true;
    }

    void BuildRows()
    {
        bool isLens = !Settings.Camera.IsCamera;
        var items = isLens ? _lenses : _cameras;
        var c = State.Camera;
        string? make = isLens ? c.LensMake : c.Make;
        string? model = isLens ? c.LensModel : c.Model;
        var roots = new List<SidebarNode>();
        foreach (var item in items)
        {
            var root = new SidebarNode
            {
                Key = item.Make,
                Label = item.Make,
                Count = item.Counts.Sum(),
                Expandable = true,
                IsExpanded = item.Make == make,
                IsSelected = item.Make == make && model is null,
                OnClick = n => SelectMake(item.Make, n),
            };
            for (int i = 0; i < item.Models.Count; i++)
            {
                var m = item.Models[i];
                root.Children.Add(new SidebarNode
                {
                    Key = m,
                    Label = m,
                    Icon = isLens ? "camera-aperture" : "camera",
                    Count = item.Counts[i],
                    Level = 1,
                    IsSelected = item.Make == make && model == m,
                    OnClick = _ => SelectModel(item.Make, m),
                });
            }
            root.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(SidebarNode.IsExpanded)) NodeList.Rebuild(Rows, _roots); };
            roots.Add(root);
        }
        _roots = roots;
        IsEmpty = roots.Count == 0;
        Rows.Clear();
        NodeList.Rebuild(Rows, roots);
    }

    void SelectMake(string make, SidebarNode node)
    {
        if (Settings.Camera.IsCamera)
        {
            State.Camera.Make = make;
            State.Camera.Model = null;
        }
        else
        {
            State.Camera.LensMake = make;
            State.Camera.LensModel = null;
        }
        node.IsExpanded = true;
        BuildRows();
        Activate();
    }

    void SelectModel(string make, string model)
    {
        if (Settings.Camera.IsCamera)
        {
            State.Camera.Make = make;
            State.Camera.Model = model;
        }
        else
        {
            State.Camera.LensMake = make;
            State.Camera.LensModel = model;
        }
        BuildRows();
        Activate();
    }
}
