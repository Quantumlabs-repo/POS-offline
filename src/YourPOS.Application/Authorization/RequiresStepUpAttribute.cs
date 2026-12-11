namespace YourPOS.Application.Authorization;

/// <summary>
/// Step-up re-authentication (SECURITY.md §6.5): even a holder of the command's <see cref="RequiresPermissionAttribute"/>
/// permission must present a fresh step-up grant (the user re-entered their OWN password, i.e. an
/// <c>OverrideGrant</c> whose approver is the requester) for that permission. Without one, AuthorizationBehavior returns
/// Forbidden <c>Auth.StepUpRequired</c>; the UI then shows the password section and re-submits.
/// Only valid together with <see cref="RequiresPermissionAttribute"/> (architecture test).
/// <para>
/// Phase 5 note (Retail Core, Stage A): introduced by the Phase 5 Inventory Lead for <c>CorrectAverageCostCommand</c>
/// (U14) and <c>RebuildInventoryCacheCommand</c> (R12) while Phase 4 builds the step-up flow in parallel; reconcile with
/// Phase 4's implementation at merge (one attribute, one enforcement point, one error code).
/// </para>
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class RequiresStepUpAttribute : Attribute;
