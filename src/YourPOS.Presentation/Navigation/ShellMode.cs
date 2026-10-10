namespace YourPOS.Presentation.Navigation;

/// <summary>The two top-level shell modes (DESIGN-SYSTEM §8.1): back office (rail + top bar) and Register (compact header, no rail).</summary>
public enum ShellMode
{
    BackOffice,
    Register,
}

/// <summary>Rail groups (DESIGN-SYSTEM §8.2): Operations above the divider, Administration below.</summary>
public enum NavigationGroup
{
    Operations,
    Administration,
}
