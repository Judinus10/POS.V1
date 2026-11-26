namespace Xpos.Application.Security;

public enum UserRole { Owner, Administrator, BranchManager, Manager, Cashier }
public enum Permission { Checkout, Dashboard, Products, Customers, Offers, SalesHistory, Refund, Reports, Finance, Settings, Messaging, ManualDiscount, ManageUsers }
public sealed record LocalIdentity(string Id, string Username, UserRole Role, string BusinessId, string BranchId, string DeviceId, bool MustChangePassword);
public sealed record ShopIdentity(string BusinessId, string BusinessName, string BranchId, string BranchName, string DeviceId, string DeviceName);
public sealed record UserSummary(string Id, string Username, UserRole Role, bool Active, bool MustChangePassword);
public static class AccessPolicy
{
    public static bool Allows(LocalIdentity? identity, Permission permission) => identity is { MustChangePassword: false } && (identity.Role switch
    {
        UserRole.Owner => true,
        UserRole.Administrator => permission != Permission.ManageUsers,
        UserRole.Manager or UserRole.BranchManager => permission is not (Permission.Settings or Permission.ManageUsers or Permission.Messaging),
        UserRole.Cashier => permission == Permission.Checkout,
        _ => false
    });
}

// Compatibility bridge for Phase 1 static application services. The WPF composition root
// installs the policy before opening any windows. Legacy standalone tests omit it.
internal static class OperationAccess
{
    private static Func<LocalIdentity?>? current;
    internal static void Configure(Func<LocalIdentity?> identity) => current = identity;
    internal static void Require(Permission permission)
    {
        if (current != null && !AccessPolicy.Allows(current(), permission))
            throw new InvalidOperationException("This operation requires an authorized operator. Sign in with an appropriate role.");
    }
    internal static void RequireActor(string actor)
    {
        if (current != null && !string.Equals(current()?.Username, actor, StringComparison.Ordinal))
            throw new InvalidOperationException("The operation does not belong to the current operator.");
    }
}
