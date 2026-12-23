using Godot;

/// <summary>
/// Pure hit-test/state helper for on-screen combat touch controls. No nodes,
/// no per-frame allocations: rects are recomputed only when the viewport size
/// changes and pointer indices are tracked as plain ints.
/// </summary>
public sealed class CombatTouchControls
{
    public enum ControlKind
    {
        None = 0,
        Fire = 1,
        ExitCab = 2,
        Reload = 3,
        Gadget = 4,
        AimZone = 5,
    }

    public const float AimZoneMinXRatio = 0.45f;

    private Vector2 _size;
    private Rect2 _fireRect;
    private Rect2 _exitRect;
    private Rect2 _reloadRect;
    private Rect2 _gadgetRect;

    private int _firePointer = -1;
    private int _exitPointer = -1;
    private int _reloadPointer = -1;
    private int _gadgetPointer = -1;
    private int _aimPointer = -1;
    private bool _visible;

    public bool Visible => _visible;
    public bool FireHeld => _firePointer >= 0;
    public bool ExitHeld => _exitPointer >= 0;
    public bool AimPointerActive => _aimPointer >= 0;
    public int AimPointerIndex => _aimPointer;
    public int FirePointerIndex => _firePointer;
    public int ExitPointerIndex => _exitPointer;
    public int ReloadPointerIndex => _reloadPointer;
    public int GadgetPointerIndex => _gadgetPointer;
    public Rect2 FireRect => _fireRect;
    public Rect2 ExitRect => _exitRect;
    public Rect2 ReloadRect => _reloadRect;
    public Rect2 GadgetRect => _gadgetRect;

    public void Reset()
    {
        _firePointer = -1;
        _exitPointer = -1;
        _reloadPointer = -1;
        _gadgetPointer = -1;
        _aimPointer = -1;
        _visible = false;
    }

    /// <summary>Shows controls after the first touch is observed.</summary>
    public void NoteTouchObserved() => _visible = true;

    public void EnsureLayout(Vector2 size)
    {
        if (size.X < 64.0f || size.Y < 64.0f)
            return;
        if (_size == size)
            return;
        _size = size;
        float scale = Mathf.Clamp(Mathf.Min(size.X, size.Y) / 720.0f, 0.75f, 1.35f);
        float margin = 28.0f * scale;

        // Keep FIRE clear of the retro speedometer in the bottom-right corner.
        // The gap is in unscaled HUD pixels because the shell's gauge has a fixed
        // 228 px footprint at the right edge across supported landscape sizes.
        float fireSide = 162.0f * scale;
        float rightReserve = 228.0f * scale;
        float fireLeft = size.X - rightReserve - fireSide;
        _fireRect = new Rect2(fireLeft, size.Y - margin - fireSide, fireSide, fireSide);

        // The left action row sits just right of the 225 px street radar and
        // above the centred bottom objective pill, so it never covers either.
        // On narrow windows where that gap cannot hold a readable row, move the
        // row above the radar instead of shrinking or overlapping FIRE.
        const float leftX = 268.0f;
        float rawAvailable = fireLeft - leftX - 16.0f;
        float available = Mathf.Max(0.0f, rawAvailable);
        bool compactRow = rawAvailable < (396.0f * scale * 0.55f);
        float fitScale = Mathf.Clamp((size.X - (margin * 2.0f)) / (396.0f * scale), 0.35f, 1.0f);
        float clusterScale = compactRow ? fitScale : Mathf.Clamp(available / (396.0f * scale), 0.55f, 1.0f);
        float cabW = 132.0f * scale * clusterScale;
        float cabH = 76.0f * scale * clusterScale;
        float smallW = 118.0f * scale * clusterScale;
        float smallH = 76.0f * scale * clusterScale;
        float gap = 14.0f * scale * clusterScale;
        float rowX = compactRow ? margin : leftX;
        float rowY = compactRow
            ? Mathf.Max(margin, size.Y - 264.0f - (10.0f * scale) - cabH)
            : size.Y - margin - (100.0f * scale) - cabH;
        _exitRect = new Rect2(rowX, rowY, cabW, cabH);

        float reloadX = rowX + cabW + gap;
        _reloadRect = new Rect2(reloadX, rowY, smallW, smallH);
        _gadgetRect = new Rect2(reloadX + smallW + gap, rowY, smallW, smallH);
    }

    public bool IsAimZone(Vector2 position, Vector2 size)
    {
        if (size.X <= 0.0f)
            return false;
        return position.X >= size.X * AimZoneMinXRatio;
    }

    /// <summary>
    /// Classifies a touch start. Buttons win over the aim zone so a button press
    /// never starts an aim drag; the right-side aim zone still works elsewhere.
    /// </summary>
    public ControlKind HitTest(Vector2 position, Vector2 size)
    {
        EnsureLayout(size);
        if (_fireRect.HasPoint(position))
            return ControlKind.Fire;
        if (_exitRect.HasPoint(position))
            return ControlKind.ExitCab;
        if (_reloadRect.HasPoint(position))
            return ControlKind.Reload;
        if (_gadgetRect.HasPoint(position))
            return ControlKind.Gadget;
        if (IsAimZone(position, size))
            return ControlKind.AimZone;
        return ControlKind.None;
    }

    /// <summary>
    /// Registers a touch press. Returns the control that claimed it. Reload/Gadget
    /// are reported as pressed-once (tap) while Fire/Cab/Aim become held owners.
    /// </summary>
    public ControlKind Press(int index, Vector2 position, Vector2 size)
    {
        ControlKind kind = HitTest(position, size);
        switch (kind)
        {
            case ControlKind.Fire:
                _firePointer = index;
                break;
            case ControlKind.ExitCab:
                _exitPointer = index;
                break;
            case ControlKind.Reload:
                _reloadPointer = index;
                break;
            case ControlKind.Gadget:
                _gadgetPointer = index;
                break;
            case ControlKind.AimZone:
                _aimPointer = index;
                break;
        }
        if (kind != ControlKind.None)
            _visible = true;
        return kind;
    }

    /// <summary>Releases a touch index and returns which control it owned.</summary>
    public ControlKind Release(int index)
    {
        if (_firePointer == index)
        {
            _firePointer = -1;
            return ControlKind.Fire;
        }
        if (_exitPointer == index)
        {
            _exitPointer = -1;
            return ControlKind.ExitCab;
        }
        if (_reloadPointer == index)
        {
            _reloadPointer = -1;
            return ControlKind.Reload;
        }
        if (_gadgetPointer == index)
        {
            _gadgetPointer = -1;
            return ControlKind.Gadget;
        }
        if (_aimPointer == index)
        {
            _aimPointer = -1;
            return ControlKind.AimZone;
        }
        return ControlKind.None;
    }

    /// <summary>Returns true when the pointer currently owns the aim zone.</summary>
    public bool IsAimPointer(int index) => _aimPointer >= 0 && _aimPointer == index;

    /// <summary>Clears held/tap pointer ownership but keeps the "seen touch" visibility.</summary>
    public void ClearPointers()
    {
        _firePointer = -1;
        _exitPointer = -1;
        _reloadPointer = -1;
        _gadgetPointer = -1;
        _aimPointer = -1;
    }

    public bool IsPressed(ControlKind kind)
    {
        return kind switch
        {
            ControlKind.Fire => _firePointer >= 0,
            ControlKind.ExitCab => _exitPointer >= 0,
            ControlKind.Reload => _reloadPointer >= 0,
            ControlKind.Gadget => _gadgetPointer >= 0,
            ControlKind.AimZone => _aimPointer >= 0,
            _ => false,
        };
    }
}
