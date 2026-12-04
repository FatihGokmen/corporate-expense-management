namespace Identity.Domain;

public static class IdentityErrors
{
    public const string InvalidRole = "identity.invalid_role";
    public const string RoleRequired = "identity.role_required";
    public const string WeakPassword = "identity.weak_password";
    public const string InvalidEmail = "identity.invalid_email";
    public const string InvalidName = "identity.invalid_name";
    public const string InvalidTenantCode = "identity.invalid_tenant_code";
    public const string EmailTaken = "identity.email_taken";
    public const string CannotRemoveOwnAdmin = "identity.cannot_remove_own_admin";
    public const string CannotDeleteSelf = "identity.cannot_delete_self";
    public const string LastAdmin = "identity.last_admin";
}
