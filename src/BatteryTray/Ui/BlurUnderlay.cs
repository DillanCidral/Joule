using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace BatteryTray.Ui;

/// <summary>
/// Fundo desfocado com opacidade regulavel, atras de uma janela por pixel
/// (painel, widget, boas-vindas). Tecnica do token-monitor (MIT,
/// github.com/Javis603/token-monitor, src/windows-dock/DockBackdrop.cs; codigo
/// nosso): uma janela sem bitmap de redirecionamento logo abaixo da janela do
/// app, pintada pelo Windows.UI.Composition com um HostBackdropBrush.
///
/// Usa COM/WinRT direto (combase.dll + vtables lidas do Windows SDK 10.0.19041)
/// para nao empacotar Microsoft.Windows.SDK.NET.dll nem WinRT.Runtime.dll
/// (~24,2 MB no disco e ~6 MB no download).
/// </summary>
internal sealed unsafe class BlurUnderlay : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    private struct DispatcherQueueOptions { public int Size, ThreadType, ApartmentType; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [DllImport("combase.dll", CharSet = CharSet.Unicode)]
    private static extern int WindowsCreateString(string sourceString, uint length, out IntPtr hstring);

    [DllImport("combase.dll")]
    private static extern int WindowsDeleteString(IntPtr hstring);

    [DllImport("combase.dll")]
    private static extern int RoGetActivationFactory(IntPtr activatableClassId, in Guid iid, out IntPtr factory);

    [DllImport("CoreMessaging.dll")] private static extern int CreateDispatcherQueueController(DispatcherQueueOptions options, out IntPtr controller);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);

    // GUIDs e slots conferidos no Windows.Foundation.UniversalApiContract.winmd / FoundationContract.winmd (10.0.19041.56).
    private static readonly Guid IidActivationFactory = new("00000035-0000-0000-C000-000000000046");
    private static readonly Guid IidClosable = new("30d5a829-7fa4-4026-83bb-d75bae4ea99e");
    private static readonly Guid IidCompositor = new("b403ca50-7f8c-4e83-985f-cc45060036d8");
    private static readonly Guid IidCompositor3 = new("c9dd8ef0-6eb1-4e3c-a658-675d9c64d4ab");
    private static readonly Guid IidCompositor5 = new("48ea31ad-7fcd-4076-a79c-90cc4b852c9b");
    private static readonly Guid IidCompositor6 = new("7a38b2bd-cec8-4eeb-830f-d8d07aedebc3");
    private static readonly Guid IidCompositorDesktopInterop = new("29e691fa-4567-4dca-b319-d0f207eb6807");
    private static readonly Guid IidCompositionTarget = new("a1bea8ba-d726-4663-8129-6b5e7927ffa6");
    private static readonly Guid IidContainerVisual = new("02f6bc74-ed20-4773-afe6-d49b4a93db32");
    private static readonly Guid IidVisualCollection = new("8b745505-fd3e-4a98-84a8-e949468c6bcb");
    private static readonly Guid IidVisual = new("117e202d-a859-4c89-873b-c2aa566788e3");
    private static readonly Guid IidSpriteVisual = new("08e05581-1ad1-4f97-9757-402d76e4233b");

    private const int WM_WINDOWPOSCHANGED = 0x0047, WM_NCHITTEST = 0x0084, WM_MOUSEACTIVATE = 0x0021;
    private const uint SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW = 0x40, SWP_HIDEWINDOW = 0x80, SWP_NOOWNERZORDER = 0x200;

    // Compositor e DispatcherQueue vivem o app inteiro na thread da UI.
    private static IntPtr _queue;
    private static IntPtr _compositor;
    private static IntPtr _compositor3;
    private static IntPtr _compositor5;
    private static IntPtr _compositor6;
    private static IntPtr _compositorDesktop;

    private readonly IntPtr _ownerHwnd;
    private readonly HwndSource _host;
    private readonly HwndSource? _ownerSource;
    private readonly HwndSourceHook _ownerHook;
    private IntPtr _target;        // IDesktopWindowTarget
    private IntPtr _targetBase;    // ICompositionTarget
    private IntPtr _root;          // IContainerVisual
    private IntPtr _rootVisual;    // IVisual
    private IntPtr _children;      // IVisualCollection
    private IntPtr _brush;         // ICompositionBrush (HostBackdropBrush)

    private readonly List<(IntPtr Sprite, IntPtr SpriteVisual, IntPtr Clip, IntPtr Geom)> _active = new();
    private IReadOnlyList<Int32Rect>? _shapes = Array.Empty<Int32Rect>();
    private float _radius;
    private float _opacity;
    private bool _hasLast;
    private bool _lastShow;
    private float _lastRadius;
    private Int32Rect[] _lastShapes = Array.Empty<Int32Rect>();
    private bool _disposed;

    /// <summary>Cria a camada atras de <paramref name="owner"/> (com handle ja criado); nulo se o Windows nao deixar.</summary>
    public static BlurUnderlay? Attach(Window owner)
    {
        try { return new BlurUnderlay(owner); }
        catch (Exception ex) { Core.Log.Error("BlurUnderlay", ex); return null; }
    }

    private BlurUnderlay(Window owner)
    {
        _ownerHwnd = new WindowInteropHelper(owner).EnsureHandle();
        EnsureCompositor();

        bool topmost = owner.Topmost;
        // WS_POPUP; NOREDIRECTIONBITMAP | NOACTIVATE | TOOLWINDOW | TRANSPARENT (| TOPMOST so quando o dono tambem e').
        _host = new HwndSource(new HwndSourceParameters("JouleBlur")
        {
            WindowStyle = unchecked((int)0x80000000),
            ExtendedWindowStyle = 0x00200000 | 0x08000000 | 0x80 | 0x20 | (topmost ? 0x8 : 0),
            Width = 1,
            Height = 1,
        });
        _host.AddHook((IntPtr _, int msg, IntPtr _, IntPtr _, ref bool handled) =>
        {
            if (msg == WM_NCHITTEST) { handled = true; return new IntPtr(-1); } // HTTRANSPARENT
            if (msg == WM_MOUSEACTIVATE) { handled = true; return new IntPtr(3); } // MA_NOACTIVATE
            return IntPtr.Zero;
        });
        int on = 1;
        DwmSetWindowAttribute(_host.Handle, 17, ref on, sizeof(int)); // DWMWA_USE_HOSTBACKDROPBRUSH

        try
        {
            IntPtr target = IntPtr.Zero;
            Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int, IntPtr*, int>)Vtbl(_compositorDesktop)[3])(_compositorDesktop, _host.Handle, topmost ? 1 : 0, &target));
            _target = target;
            _targetBase = Qi(_target, IidCompositionTarget);

            IntPtr root = IntPtr.Zero;
            Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)Vtbl(_compositor)[9])(_compositor, &root)); // CreateContainerVisual
            _root = root;
            _rootVisual = Qi(_root, IidVisual);
            IntPtr children = IntPtr.Zero;
            Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)Vtbl(_root)[6])(_root, &children)); // get_Children
            _children = children;

            IntPtr brush = IntPtr.Zero;
            Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)Vtbl(_compositor3)[6])(_compositor3, &brush)); // CreateHostBackdropBrush
            _brush = brush;

            Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int>)Vtbl(_targetBase)[7])(_targetBase, _rootVisual)); // put_Root
        }
        catch
        {
            Dispose();
            throw;
        }

        _ownerSource = HwndSource.FromHwnd(_ownerHwnd);
        _ownerHook = (IntPtr _, int msg, IntPtr _, IntPtr _, ref bool _) =>
        {
            if (msg == WM_WINDOWPOSCHANGED) Sync(forcePos: true);
            return IntPtr.Zero;
        };
        _ownerSource?.AddHook(_ownerHook);
        owner.Closed += (_, _) => Dispose();
    }

    private static void EnsureCompositor()
    {
        if (_compositor != IntPtr.Zero) return;
        if (_queue == IntPtr.Zero)
            Marshal.ThrowExceptionForHR(CreateDispatcherQueueController(
                new DispatcherQueueOptions { Size = Marshal.SizeOf<DispatcherQueueOptions>(), ThreadType = 2, ApartmentType = 2 }, out _queue));

        IntPtr hstr = IntPtr.Zero;
        IntPtr factory = IntPtr.Zero;
        IntPtr comp = IntPtr.Zero;
        try
        {
            const string className = "Windows.UI.Composition.Compositor";
            Check(WindowsCreateString(className, (uint)className.Length, out hstr));
            Check(RoGetActivationFactory(hstr, IidActivationFactory, out factory));
            Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)Vtbl(factory)[6])(factory, &comp)); // ActivateInstance

            _compositor = Qi(comp, IidCompositor);
            _compositor3 = Qi(comp, IidCompositor3);
            _compositor5 = Qi(comp, IidCompositor5);
            _compositor6 = Qi(comp, IidCompositor6);
            _compositorDesktop = Qi(comp, IidCompositorDesktopInterop);
        }
        catch
        {
            Release(ref _compositorDesktop);
            Release(ref _compositor6);
            Release(ref _compositor5);
            Release(ref _compositor3);
            Release(ref _compositor);
            throw;
        }
        finally
        {
            if (comp != IntPtr.Zero) Marshal.Release(comp);
            if (factory != IntPtr.Zero) Marshal.Release(factory);
            if (hstr != IntPtr.Zero) WindowsDeleteString(hstr);
        }
    }

    /// <summary>
    /// Formas desfocadas, em pixels da janela do app (nulo = a janela inteira),
    /// com cantos de <paramref name="radius"/> px; <paramref name="opacity"/> de 0 a 1.
    /// Lista vazia esconde a camada.
    /// </summary>
    public void Update(IReadOnlyList<Int32Rect>? shapes, double radius, double opacity)
    {
        if (_disposed) return;
        try
        {
            _shapes = shapes is null ? null : shapes.ToArray();
            _radius = (float)radius;
            float clamped = (float)Math.Clamp(opacity, 0, 1);
            if (!_hasLast || clamped != _opacity)
            {
                Check(((delegate* unmanaged[Stdcall]<IntPtr, float, int>)Vtbl(_rootVisual)[23])(_rootVisual, clamped)); // put_Opacity
                _opacity = clamped;
            }
            Sync(forcePos: false);
        }
        catch (Exception ex)
        {
            _hasLast = false;
            Core.Log.Error("BlurUnderlay.Update", ex);
        }
    }

    private void Sync(bool forcePos)
    {
        if (_disposed) return;
        try
        {
            if (!GetWindowRect(_ownerHwnd, out var r)) return;
            int w = r.Right - r.Left, h = r.Bottom - r.Top;
            if (w <= 0 || h <= 0) return;
            int count = _shapes?.Count ?? 1;
            bool show = count > 0 && _opacity > 0 && IsWindowVisible(_ownerHwnd) && !IsIconic(_ownerHwnd);

            bool sameShapes = _hasLast && show == _lastShow && (!show || (_radius == _lastRadius && ShapesEqual(w, h)));
            if (!sameShapes)
            {
                ClearActive();
                if (show)
                {
                    for (int i = 0; i < count; i++)
                    {
                        var s = _shapes is null ? new Int32Rect(0, 0, w, h) : _shapes[i];
                        AddSprite(s, _radius);
                    }
                }
                _lastShow = show;
                _lastRadius = _radius;
                _lastShapes = show ? SnapshotShapes(w, h) : Array.Empty<Int32Rect>();
                _hasLast = true;
                forcePos = true;
            }

            if (forcePos)
            {
                // Logo abaixo da janela do app, nunca por cima do texto dela.
                SetWindowPos(_host.Handle, _ownerHwnd, r.Left, r.Top, w, h,
                    SWP_NOACTIVATE | SWP_NOOWNERZORDER | (show ? SWP_SHOWWINDOW : SWP_HIDEWINDOW));
            }
        }
        catch (Exception ex)
        {
            _hasLast = false;
            Core.Log.Error("BlurUnderlay.Sync", ex);
        }
    }

    private bool ShapesEqual(int w, int h)
    {
        int count = _shapes?.Count ?? 1;
        if (_lastShapes.Length != count) return false;
        for (int i = 0; i < count; i++)
        {
            var s = _shapes is null ? new Int32Rect(0, 0, w, h) : _shapes[i];
            if (s != _lastShapes[i]) return false;
        }
        return true;
    }

    private Int32Rect[] SnapshotShapes(int w, int h)
    {
        if (_shapes is null) return new[] { new Int32Rect(0, 0, w, h) };
        var copy = new Int32Rect[_shapes.Count];
        for (int i = 0; i < copy.Length; i++) copy[i] = _shapes[i];
        return copy;
    }

    private void AddSprite(Int32Rect s, float radius)
    {
        IntPtr geom = IntPtr.Zero, clip = IntPtr.Zero, sprite = IntPtr.Zero, spriteVisual = IntPtr.Zero;
        try
        {
            Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)Vtbl(_compositor5)[20])(_compositor5, &geom)); // CreateRoundedRectangleGeometry
            var size = Pack(new Vector2(s.Width, s.Height));
            var corner = Pack(new Vector2(radius, radius));
            Check(((delegate* unmanaged[Stdcall]<IntPtr, ulong, int>)Vtbl(geom)[11])(geom, size)); // put_Size
            Check(((delegate* unmanaged[Stdcall]<IntPtr, ulong, int>)Vtbl(geom)[7])(geom, corner)); // put_CornerRadius

            Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr*, int>)Vtbl(_compositor6)[7])(_compositor6, geom, &clip)); // CreateGeometricClip(geometry)
            Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)Vtbl(_compositor)[22])(_compositor, &sprite)); // CreateSpriteVisual
            spriteVisual = Qi(sprite, IidVisual);

            Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int>)Vtbl(sprite)[7])(sprite, _brush)); // put_Brush
            var offset = new Vector3(s.X, s.Y, 0);
            Check(((delegate* unmanaged[Stdcall]<IntPtr, Vector3*, int>)Vtbl(spriteVisual)[21])(spriteVisual, &offset)); // put_Offset (12 bytes: por ponteiro na ABI x64)
            Check(((delegate* unmanaged[Stdcall]<IntPtr, ulong, int>)Vtbl(spriteVisual)[36])(spriteVisual, size)); // put_Size (8 bytes: por valor em RDX)
            Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int>)Vtbl(spriteVisual)[15])(spriteVisual, clip)); // put_Clip

            Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int>)Vtbl(_children)[9])(_children, spriteVisual)); // InsertAtTop
            _active.Add((sprite, spriteVisual, clip, geom));
        }
        catch
        {
            CloseAndRelease(ref spriteVisual);
            Release(ref sprite);
            CloseAndRelease(ref clip);
            CloseAndRelease(ref geom);
            throw;
        }
    }

    private void ClearActive()
    {
        if (_children != IntPtr.Zero)
            ((delegate* unmanaged[Stdcall]<IntPtr, int>)Vtbl(_children)[12])(_children); // RemoveAll
        foreach (var item in _active)
        {
            var (sprite, spriteVisual, clip, geom) = item;
            Release(ref spriteVisual);
            CloseAndRelease(ref sprite);
            CloseAndRelease(ref clip);
            CloseAndRelease(ref geom);
        }
        _active.Clear();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _ownerSource?.RemoveHook(_ownerHook);
        if (_targetBase != IntPtr.Zero)
            ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int>)Vtbl(_targetBase)[7])(_targetBase, IntPtr.Zero); // put_Root(null)
        ClearActive();
        Release(ref _children);
        Release(ref _rootVisual);
        CloseAndRelease(ref _root);
        CloseAndRelease(ref _brush);
        Release(ref _targetBase);
        CloseAndRelease(ref _target);
        _host?.Dispose();
    }

    // Struct de 8 bytes (Vector2) vai em RDX como inteiro de 64 bits no Windows x64 ABI.
    private static ulong Pack(Vector2 v) => Unsafe.BitCast<Vector2, ulong>(v);

    private static nint* Vtbl(IntPtr obj) => *(nint**)obj;

    private static IntPtr Qi(IntPtr obj, Guid iid)
    {
        Check(Marshal.QueryInterface(obj, in iid, out IntPtr result));
        return result;
    }

    private static void Check(int hr)
    {
        if (hr < 0) Marshal.ThrowExceptionForHR(hr);
    }

    private static void Release(ref IntPtr ptr)
    {
        if (ptr == IntPtr.Zero) return;
        Marshal.Release(ptr);
        ptr = IntPtr.Zero;
    }

    private static void CloseAndRelease(ref IntPtr ptr)
    {
        if (ptr == IntPtr.Zero) return;
        if (Marshal.QueryInterface(ptr, in IidClosable, out IntPtr closable) >= 0)
        {
            try { ((delegate* unmanaged[Stdcall]<IntPtr, int>)Vtbl(closable)[6])(closable); }
            finally { Marshal.Release(closable); }
        }
        Marshal.Release(ptr);
        ptr = IntPtr.Zero;
    }
}
