using CO4029_BE.Application.Exceptions;
using CO4029_BE.Domain.Constants;
using CO4029_BE.Domain.Entities;

namespace CO4029_BE.Utils;

public static class AuthorizeHelper
{
    public static bool AuthorizeForEmployee(User user)
    {
        return string.Equals(user.role, UserRoles.Employee, StringComparison.OrdinalIgnoreCase)
               || AuthorizeForAdmin(user);
    }

    public static bool AuthorizeForAdmin(User user)
    {
        return string.Equals(user.role, UserRoles.Admin, StringComparison.OrdinalIgnoreCase);
    }

    public const string StaffOnlyMessage = "Bạn không có quyền sử dụng chức năng này.";
    public const string AdminOnlyMessage = "Chỉ quản trị viên được thực hiện thao tác này.";

    /// <summary>Employee or Admin, else 403.</summary>
    public static void RequireStaff(User user)
    {
        if (!AuthorizeForEmployee(user))
            throw new ForbiddenAccessException(StaffOnlyMessage);
    }

    /// <summary>Admin, else 403 with a Vietnamese message.</summary>
    public static void RequireAdmin(User user)
    {
        if (!AuthorizeForAdmin(user))
            throw new ForbiddenAccessException(AdminOnlyMessage);
    }

    public static void EnsureAdmin(User user)
    {
        if (!AuthorizeForAdmin(user))
        {
            throw new ForbiddenAccessException("Admin permission is required.");
        }
    }
}
