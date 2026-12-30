using FreeSql;
using Microsoft.AspNetCore.Identity;
using MySqlConnector;
using ZhonTai.Admin.Core.Configs;
using ZhonTai.Admin.Core.Db;
using ZhonTai.Admin.Domain.User;
using ZhonTai.Admin.Domain.UserRole;
using ZhonTai.Admin.Domain.PermissionApi;
using ZhonTai.Admin.Repositories;

sealed class LocalSeed(string password) : CustomSyncData
{
    protected override T[] GetData<T>(bool isTenant = false, string path = "InitData/Admin")
    {
        var rows = base.GetData<T>(isTenant,path) ?? throw new InvalidDataException(typeof(T).Name);
        if (typeof(T) == typeof(UserEntity))
        {
            var admin = rows.Cast<UserEntity>().Single();
            if (admin.UserName != "admin" || password.Length < 20) throw new InvalidDataException("Admin");
            admin.Password = new PasswordHasher<UserEntity>().HashPassword(admin,password);
            admin.PasswordEncryptType = PasswordEncryptType.PasswordHasher;
        }
        return rows.Where(row => row is not UserRoleEntity { Id: 510322210627653, RoleId: 161223412080709 }
                              && row is not PermissionApiEntity { Id: 360709080879174, ApiId: 0 }).ToArray();
    }
}
