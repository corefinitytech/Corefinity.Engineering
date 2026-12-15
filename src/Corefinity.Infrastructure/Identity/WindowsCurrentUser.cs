using Corefinity.Application.Common.Abstractions;

namespace Corefinity.Infrastructure.Identity;

/// <summary>The signed-in operating-system account. Recorded for traceability; it is not an authorization check.</summary>
internal sealed class WindowsCurrentUser : ICurrentUser
{
    public string Name { get; } = string.IsNullOrEmpty(Environment.UserDomainName)
        ? Environment.UserName
        : $"{Environment.UserDomainName}\\{Environment.UserName}";
}
