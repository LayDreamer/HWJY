using System;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using FreeSql;
using Microsoft.AspNetCore.Identity;
using ZhonTai.Admin.Core.Configs;
using ZhonTai.Admin.Domain.User;

namespace ZhonTai.Admin.Tests.Acceptance;

/// <summary>One xUnit class per isolated host environment. Restarts share the fixture, never a published config.</summary>
public sealed class AcceptanceHostFixture : IDisposable
{
    private readonly DirectoryInfo _config = Directory.CreateTempSubdirectory("hwjy-host-");
    internal string ConfigPath => _config.FullName;
    internal string UserName { get; } = "acc" + Convert.ToHexString(RandomNumberGenerator.GetBytes(10));
    internal string Password { get; } = Convert.ToBase64String(RandomNumberGenerator.GetBytes(24));
    internal string SigningKey { get; } = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
    private bool _initialized;

    public AcceptanceHostFixture()
    {
        try
        {
            foreach (var file in Directory.EnumerateFiles(Path.Combine(AppContext.BaseDirectory, "ConfigCenter"), "*.json"))
            {
                var name = Path.GetFileNameWithoutExtension(file);
                if (!name.Contains('.')) File.Copy(file, Path.Combine(ConfigPath, Path.GetFileName(file)));
            }
        }
        catch { Dispose(); throw; }
    }

    internal void WriteJwt(string environment)
    {
        if (environment is not ("HostMySqlAcceptance" or "P0DataPermissionAcceptance"))
            throw new ArgumentOutOfRangeException(nameof(environment));
        File.WriteAllText(Path.Combine(ConfigPath, $"jwtconfig.{environment}.json"),
            JsonSerializer.Serialize(new { JwtConfig = new { SecurityKey = SigningKey } }));
    }

    // SyncData preserves this seed's ID and grants. Only bind an empty seed in the verified test schema.
    internal void EnsureAdmin()
    {
        const long seedId = 161223411986501;
        var connection = P0MySqlAcceptanceEnvironment.RequireConnection("ADMINCORE_HOST_MYSQL");
        using var db = new FreeSqlBuilder().UseConnectionString(DataType.MySql, connection).UseAutoSyncStructure(false).Build();
        var user = db.Select<UserEntity>().Where(u => u.Id == seedId).ToOne()
            ?? throw new InvalidOperationException("Acceptance administrator seed missing.");
        var hasher = new PasswordHasher<UserEntity>();
        if (!_initialized)
        {
            if (user.UserName != "admin" || !string.IsNullOrEmpty(user.Password))
                throw new InvalidOperationException("Refusing to replace an existing identity.");
            user.UserName = UserName;
            var hash = hasher.HashPassword(user, Password);
            var changed = db.Update<UserEntity>()
                .Set(u => u.UserName, UserName)
                .Set(u => u.Password, hash)
                .Set(u => u.PasswordEncryptType, PasswordEncryptType.PasswordHasher)
                .Where(u => u.Id == seedId && u.UserName == "admin" && (u.Password == null || u.Password == ""))
                .ExecuteAffrows();
            if (changed != 1) throw new InvalidOperationException("Unexpected acceptance seed state.");
            _initialized = true;
        }
        else if (user.UserName != UserName || user.PasswordEncryptType != PasswordEncryptType.PasswordHasher ||
                 hasher.VerifyHashedPassword(user, user.Password, Password) == PasswordVerificationResult.Failed)
            throw new InvalidOperationException("Acceptance identity changed after initialization.");
    }

    public void Dispose() => _config.Delete(recursive: true);
}
