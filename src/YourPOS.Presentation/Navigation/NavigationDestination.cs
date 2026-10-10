namespace YourPOS.Presentation.Navigation;

/// <summary>
/// A page the shell can navigate to (P3-D3). Phases 4 to 7 register their own destinations with
/// <see cref="NavigationServiceCollectionExtensions.AddNavigationDestination{TViewModel}"/>; Phase 3 registers none
/// except the Debug-only component gallery.
/// </summary>
/// <param name="Id">Stable identifier (for example <c>products</c>), used for analytics-free bookkeeping such as "last back-office page".</param>
/// <param name="LabelKey">Resource key of the rail label and the page breadcrumb.</param>
/// <param name="IconKind">Icon catalog name (<c>Box</c>, <c>Settings</c>...), see Themes/Tokens/Icons.xaml.</param>
/// <param name="RequiredPermission">A <c>PermissionCodes</c> constant, or <see langword="null"/> when any state may open it. Convenience only: the pipeline enforces.</param>
/// <param name="Group">Rail group.</param>
/// <param name="Order">Position within the group (ascending); the order is fixed (DESIGN-SYSTEM §8.2).</param>
/// <param name="ViewModelType">The transient ViewModel resolved from DI at each navigation.</param>
/// <param name="Mode">The shell mode this page lives in. A <see cref="ShellMode.Register"/> page hides the rail.</param>
/// <param name="IsDebugOnly">Only registered and shown in Debug builds (the component gallery).</param>
public sealed record NavigationDestination(
    string Id,
    string LabelKey,
    string IconKind,
    string? RequiredPermission,
    NavigationGroup Group,
    int Order,
    Type ViewModelType,
    ShellMode Mode = ShellMode.BackOffice,
    bool IsDebugOnly = false);
