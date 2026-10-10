using CommunityToolkit.Mvvm.ComponentModel;
using YourPOS.Application.Authorization;
using YourPOS.Presentation.Localization;

namespace YourPOS.Presentation.Identity;

/// <summary>One permission checkbox of the role editor.</summary>
public sealed partial class PermissionItemViewModel : ObservableObject
{
    private readonly Action _changed;

    public PermissionItemViewModel(PermissionDefinition definition, bool isGranted, bool isEditable, Action changed)
    {
        ArgumentNullException.ThrowIfNull(definition);
        Code = definition.Code;
        Label = LocalizedText.Of("Permission." + definition.Code);
        IsEditable = isEditable;
        RequiresStepUp = definition.RequiresStepUp;
        IsOwnerReserved = definition.IsOwnerReserved;
        _isGranted = isGranted;
        _changed = changed;
    }

    public string Code { get; }

    public LocalizedText Label { get; }

    /// <summary>Only the Owner can change roles; the Owner role and Owner-reserved permissions are fixed.</summary>
    public bool IsEditable { get; }

    public bool RequiresStepUp { get; }

    public bool IsOwnerReserved { get; }

    [ObservableProperty]
    private bool _isGranted;

    partial void OnIsGrantedChanged(bool value) => _changed();
}

/// <summary>A titled group of permissions (<c>sales</c>, <c>inventory</c>, ...), titled with <c>PermissionGroup.{area}</c>.</summary>
public sealed record PermissionGroupViewModel(LocalizedText Title, IReadOnlyList<PermissionItemViewModel> Items);
