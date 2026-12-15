namespace Corefinity.Application.Common.Abstractions;

/// <summary>The person operating the application, recorded on audit events and approvals.</summary>
public interface ICurrentUser
{
    /// <summary>Account name such as <c>DOMAIN\user</c>. Not an authenticated identity; there are no roles yet.</summary>
    string Name { get; }
}
