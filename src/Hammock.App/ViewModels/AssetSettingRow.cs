using System.Collections.ObjectModel;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using Hammock.App.Resources;
using Hammock.Model.Templates;

namespace Hammock.App.ViewModels;

/// <summary>One of the project's pictures in the picture chooser; <see cref="Picture"/> is null until it is read.</summary>
internal sealed record AssetTile(string Asset, Bitmap? Picture, bool IsChosen)
{
    public string Name => Path.GetFileNameWithoutExtension(Asset);
}

/// <summary>Which of the project's pictures a Picture file node lays: shown small, chosen from the others or from a file.</summary>
internal sealed partial class AssetSettingRow : NodeSettingRow
{
    private string? _asset;
    private bool _isOpen;

    public AssetSettingRow(NodeEditorViewModel owner, LookNode node, string name, string? asset)
        : base(owner, node, name)
    {
        _asset = asset;
        _picture = asset is null ? null : owner.Thumbnail(asset);
    }

    /// <summary>The chosen picture, small.</summary>
    [ObservableProperty]
    private Bitmap? _picture;

    public string Description => _asset ?? Strings.Nodes_ChoosePicture;

    /// <summary>The project's pictures, once the chooser is open.</summary>
    public ObservableCollection<AssetTile> Tiles { get; } = [];

    public bool HasNone => Tiles.Count == 0;

    public override string Key => $"asset/{Node.Id}/{Name}/{_asset}";

    public override bool CanShow(NodeSettingRow now) => IsSameSetting(now);

    public override void Show(NodeSettingRow now)
    {
        var row = (AssetSettingRow)now;
        _asset = row._asset;
        Picture = row.Picture;
        OnPropertyChanged(nameof(Description));
        if (_isOpen)
        {
            List();
        }
    }

    public void Open()
    {
        _isOpen = true;
        List();
    }

    public void Close() => _isOpen = false;

    public void Choose(AssetTile tile)
    {
        ArgumentNullException.ThrowIfNull(tile);
        Set(new AssetSetting(tile.Asset));
    }

    /// <summary>Copies a picture file into the project and lays it.</summary>
    public async Task ChooseFileAsync()
    {
        if (await Owner.AddPictureAsync() is { } asset)
        {
            Set(new AssetSetting(asset));
        }
    }

    private void List()
    {
        Tiles.Clear();
        foreach (var asset in Owner.Assets())
        {
            Tiles.Add(new AssetTile(asset, Owner.Thumbnail(asset), asset == _asset));
        }

        OnPropertyChanged(nameof(HasNone));
    }
}
