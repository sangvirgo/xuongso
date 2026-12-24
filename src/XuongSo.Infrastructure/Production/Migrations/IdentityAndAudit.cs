using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace XuongSo.Infrastructure.Production.Migrations;

[DbContext(typeof(ProductionDbContext))]
[Migration("20261224104000_IdentityAndAudit")]
public sealed class IdentityAndAudit : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("""
            CREATE TABLE dbo.AspNetRoles (
                Id nvarchar(450) NOT NULL CONSTRAINT PK_AspNetRoles PRIMARY KEY,
                Name nvarchar(256) NULL, NormalizedName nvarchar(256) NULL, ConcurrencyStamp nvarchar(max) NULL
            );
            CREATE UNIQUE INDEX RoleNameIndex ON dbo.AspNetRoles(NormalizedName) WHERE NormalizedName IS NOT NULL;

            CREATE TABLE dbo.AspNetUsers (
                Id nvarchar(450) NOT NULL CONSTRAINT PK_AspNetUsers PRIMARY KEY,
                LineId int NULL,
                UserName nvarchar(256) NULL, NormalizedUserName nvarchar(256) NULL,
                Email nvarchar(256) NULL, NormalizedEmail nvarchar(256) NULL,
                EmailConfirmed bit NOT NULL, PasswordHash nvarchar(max) NULL,
                SecurityStamp nvarchar(max) NULL, ConcurrencyStamp nvarchar(max) NULL,
                PhoneNumber nvarchar(max) NULL, PhoneNumberConfirmed bit NOT NULL,
                TwoFactorEnabled bit NOT NULL, LockoutEnd datetimeoffset NULL, LockoutEnabled bit NOT NULL,
                AccessFailedCount int NOT NULL
            );
            CREATE INDEX EmailIndex ON dbo.AspNetUsers(NormalizedEmail);
            CREATE UNIQUE INDEX UserNameIndex ON dbo.AspNetUsers(NormalizedUserName) WHERE NormalizedUserName IS NOT NULL;

            CREATE TABLE dbo.AspNetRoleClaims (
                Id int IDENTITY PRIMARY KEY,
                RoleId nvarchar(450) NOT NULL REFERENCES dbo.AspNetRoles(Id) ON DELETE CASCADE,
                ClaimType nvarchar(max) NULL, ClaimValue nvarchar(max) NULL
            );
            CREATE INDEX IX_AspNetRoleClaims_RoleId ON dbo.AspNetRoleClaims(RoleId);

            CREATE TABLE dbo.AspNetUserClaims (
                Id int IDENTITY PRIMARY KEY,
                UserId nvarchar(450) NOT NULL REFERENCES dbo.AspNetUsers(Id) ON DELETE CASCADE,
                ClaimType nvarchar(max) NULL, ClaimValue nvarchar(max) NULL
            );
            CREATE INDEX IX_AspNetUserClaims_UserId ON dbo.AspNetUserClaims(UserId);

            CREATE TABLE dbo.AspNetUserLogins (
                LoginProvider nvarchar(128) NOT NULL, ProviderKey nvarchar(128) NOT NULL,
                ProviderDisplayName nvarchar(max) NULL,
                UserId nvarchar(450) NOT NULL REFERENCES dbo.AspNetUsers(Id) ON DELETE CASCADE,
                PRIMARY KEY (LoginProvider, ProviderKey)
            );
            CREATE INDEX IX_AspNetUserLogins_UserId ON dbo.AspNetUserLogins(UserId);

            CREATE TABLE dbo.AspNetUserRoles (
                UserId nvarchar(450) NOT NULL REFERENCES dbo.AspNetUsers(Id) ON DELETE CASCADE,
                RoleId nvarchar(450) NOT NULL REFERENCES dbo.AspNetRoles(Id) ON DELETE CASCADE,
                PRIMARY KEY (UserId, RoleId)
            );
            CREATE INDEX IX_AspNetUserRoles_RoleId ON dbo.AspNetUserRoles(RoleId);

            CREATE TABLE dbo.AspNetUserTokens (
                UserId nvarchar(450) NOT NULL REFERENCES dbo.AspNetUsers(Id) ON DELETE CASCADE,
                LoginProvider nvarchar(128) NOT NULL, Name nvarchar(128) NOT NULL, Value nvarchar(max) NULL,
                PRIMARY KEY (UserId, LoginProvider, Name)
            );

            CREATE TABLE dbo.Permissions (
                Code nvarchar(100) NOT NULL PRIMARY KEY
            );
            CREATE TABLE dbo.RolePermissions (
                RoleId nvarchar(450) NOT NULL REFERENCES dbo.AspNetRoles(Id) ON DELETE CASCADE,
                PermissionCode nvarchar(100) NOT NULL REFERENCES dbo.Permissions(Code) ON DELETE CASCADE,
                PRIMARY KEY (RoleId, PermissionCode)
            );
            CREATE INDEX IX_RolePermissions_PermissionCode ON dbo.RolePermissions(PermissionCode);

            CREATE TABLE dbo.AuditRecords (
                Id bigint IDENTITY PRIMARY KEY, Entity nvarchar(128) NOT NULL, EntityId nvarchar(512) NOT NULL,
                [Action] nvarchar(16) NOT NULL, OldJson nvarchar(max) NULL, NewJson nvarchar(max) NULL,
                UserId nvarchar(200) NOT NULL, At datetimeoffset NOT NULL, Reason nvarchar(500) NULL
            );
            CREATE INDEX IX_AuditRecords_Entity_EntityId_At ON dbo.AuditRecords(Entity, EntityId, At);
            """);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("""
            DROP TABLE dbo.AuditRecords;
            DROP TABLE dbo.RolePermissions;
            DROP TABLE dbo.Permissions;
            DROP TABLE dbo.AspNetRoleClaims;
            DROP TABLE dbo.AspNetUserClaims;
            DROP TABLE dbo.AspNetUserLogins;
            DROP TABLE dbo.AspNetUserRoles;
            DROP TABLE dbo.AspNetUserTokens;
            DROP TABLE dbo.AspNetRoles;
            DROP TABLE dbo.AspNetUsers;
            """);
}
