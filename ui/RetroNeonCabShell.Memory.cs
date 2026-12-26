using Godot;
using System;
using System.IO;

public partial class RetroNeonCabShell
{
    private static string RidePhotoPath => ProjectSettings.GlobalizePath(
        HarnessProfile.Resolve("user://pain_taxi_ride_photo.png"));
    private ImageTexture _ridePhotoTexture, _candidatePhoto;
    private TextureRect _ridePhotoThumbnail, _ridePhotoLarge;
    private Button _ridePhotoBox, _lastPhoto;
    private Control _photoOverlay;
    private Button _photoClose, _photoReturn;
    private int _photoGeneration;
    private string _photoByline;
    public bool HasRidePhoto => _ridePhotoTexture != null;

    internal async void QueueRidePhoto()
    {
        if (_performanceWorld || DisplayServer.GetName() == "headless") return;
        _candidatePhoto = null;
        int generation = ++_photoGeneration;
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        if (!IsInstanceValid(this) || !IsInsideTree() || generation != _photoGeneration ||
            _currentScreen != ShellScreen.Gameplay || TaxiMode.Instance?.ActiveRequest != "SLIDE") return;

        // Sample only the game viewport. Avoid the HUD and the dashboard at the edges.
        using var image = GetViewport().GetTexture().GetImage();
        if (image == null || image.IsEmpty()) return;
        int width = Math.Min(image.GetWidth() * 48 / 100, image.GetHeight() * 7 / 8);
        if (width < 80) return;
        int height = width * 9 / 20;
        using var cropped = image.GetRegion(new Rect2I((image.GetWidth() - width) / 2,
            (int)(image.GetHeight() * .636f) - height / 2, width, height));
        cropped.Resize(600, 270, Image.Interpolation.Bilinear);
        _candidatePhoto = ImageTexture.CreateFromImage(cropped);
    }

    internal void KeepRidePhoto(string rider)
    {
        _ridePhotoTexture = _candidatePhoto;
        _candidatePhoto = null;
        _photoByline = string.IsNullOrWhiteSpace(rider) ? "CLEAN SLIDE" : rider + "  /  CLEAN SLIDE";
    }

    private void BuildRidePhoto(VBoxContainer summaryColumn)
    {
        _ridePhotoBox = new Button { Name = "RidePhotoButton", CustomMinimumSize = new Vector2(212, 100),
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter, Visible = false,
            TooltipText = "Open the corner photo" };
        _ridePhotoThumbnail = new TextureRect { Name = "RidePhotoThumbnail",
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = Control.MouseFilterEnum.Ignore };
        ConfigureFullRect(_ridePhotoThumbnail);
        _ridePhotoBox.AddChild(_ridePhotoThumbnail);
        summaryColumn.AddChild(_ridePhotoBox);
        _ridePhotoBox.Pressed += () => OpenRidePhoto(_ridePhotoBox);
    }

    private void BuildPhotoViewer()
    {
        _photoOverlay = FullRectControl("RidePhotoViewer");
        _photoOverlay.MouseFilter = Control.MouseFilterEnum.Stop;
        _photoOverlay.Visible = false;
        _photoOverlay.AddChild(FullRectColor("Shade", new Color(.025f, .02f, .08f, .96f)));
        _ridePhotoLarge = new TextureRect { Name = "CornerPhoto",
            AnchorLeft = .13f, AnchorRight = .87f, AnchorTop = .1f, AnchorBottom = .8f,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered };
        _photoOverlay.AddChild(_ridePhotoLarge);
        _photoClose = MakePixelButton("BACK", true, 210, 50);
        _photoClose.Name = "CloseCornerPhoto";
        _photoClose.AnchorLeft = _photoClose.AnchorRight = .5f;
        _photoClose.AnchorTop = _photoClose.AnchorBottom = .84f;
        _photoClose.OffsetLeft = -105;
        _photoClose.OffsetRight = 105;
        _photoClose.OffsetBottom = 50;
        _photoClose.Pressed += CloseRidePhoto;
        _photoOverlay.AddChild(_photoClose);
        _crtWarp.AddChild(_photoOverlay);
    }

    private void OpenRidePhoto(Button source)
    {
        var texture = _ridePhotoTexture;
        if (source == _lastPhoto)
        {
            using var image = Image.LoadFromFile(RidePhotoPath);
            if (image == null || image.IsEmpty()) return;
            texture = ImageTexture.CreateFromImage(image);
        }
        if (texture == null) return;
        _photoReturn = source;
        _ridePhotoLarge.Texture = texture;
        _photoOverlay.Visible = true;
        _photoOverlay.MoveToFront();
        _photoClose.GrabFocus();
    }

    private void CloseRidePhoto()
    {
        _photoOverlay.Visible = false;
        _ridePhotoLarge.Texture = null;
        if (IsInstanceValid(_photoReturn) && _photoReturn.IsVisibleInTree()) _photoReturn.GrabFocus();
    }

    private void ShowRidePhoto(bool show)
    {
        _ridePhotoBox.Visible = show && HasRidePhoto;
        _ridePhotoThumbnail.Texture = _ridePhotoBox.Visible ? _ridePhotoTexture : null;
        if (!_ridePhotoBox.Visible) return;
        _ridePhotoBox.TooltipText = _photoByline + "  /  Open photo";
        // Persist only a completed fare, on the receipt screen, outside the driving loop.
        try
        {
            using var image = _ridePhotoTexture.GetImage();
            if (image.SavePng(RidePhotoPath + ".tmp") == Error.Ok)
            {
                File.Move(RidePhotoPath + ".tmp", RidePhotoPath, true);
                _lastPhoto.Visible = true;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            GD.PushWarning("Corner photo available for this shift only.");
        }
    }

    private void ResetRidePhoto()
    {
        _photoGeneration++;
        _candidatePhoto = _ridePhotoTexture = null;
        ShowRidePhoto(false);
    }
}
