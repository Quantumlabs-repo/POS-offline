namespace YourPOS.Presentation.Navigation;

/// <summary>
/// Destination ids the shell itself looks up (P3-D6). A later phase that registers a page with one of these ids lights up
/// the matching shell affordance: the license banner action ("Renew license"), the "Settings → Hardware" status action,
/// the dashboard landing page.
/// </summary>
public static class WellKnownDestinations
{
    public const string Dashboard = "dashboard";
    public const string License = "license";
    public const string HardwareSettings = "settings.hardware";
    public const string Users = "users";
    public const string Roles = "roles";
    public const string Products = "products";
    public const string Categories = "categories";
    public const string Inventory = "inventory";
    public const string ComponentGallery = "debug.gallery";
}
