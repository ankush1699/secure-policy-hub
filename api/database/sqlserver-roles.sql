-- Prepares one SQL Server database. Safe to run again. sqlcmd replaces $(NAME) with environment variables.
--
--   policyhub_owner  may change the schema. Used only by the migrator.
--   policyhub_app    used by the running API. Can do only what the migrations grant.
:on error exit
SET NOCOUNT ON;

-- The password policy asks for symbols. These passwords are 192 random bits.
IF SUSER_ID('policyhub_owner') IS NULL
    CREATE LOGIN policyhub_owner WITH PASSWORD = '$(OWNER_DB_PASSWORD)', CHECK_POLICY = OFF;
IF SUSER_ID('policyhub_app') IS NULL
    CREATE LOGIN policyhub_app WITH PASSWORD = '$(APP_DB_PASSWORD)', CHECK_POLICY = OFF;
GO

IF DB_ID('$(DATABASE)') IS NULL
    CREATE DATABASE [$(DATABASE)];
GO

-- Readers see the last committed version instead of waiting for writers, as in PostgreSQL.
IF (SELECT is_read_committed_snapshot_on FROM sys.databases WHERE name = '$(DATABASE)') = 0
    ALTER DATABASE [$(DATABASE)] SET READ_COMMITTED_SNAPSHOT ON;
GO

USE [$(DATABASE)];
IF USER_ID('policyhub_owner') IS NULL
BEGIN
    CREATE USER policyhub_owner FOR LOGIN policyhub_owner;
    ALTER ROLE db_owner ADD MEMBER policyhub_owner;
END
IF USER_ID('policyhub_app') IS NULL
    CREATE USER policyhub_app FOR LOGIN policyhub_app;
GO
