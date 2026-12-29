USE [master];
GO

-- Create database if missing
IF DB_ID(N'Utopia') IS NULL
    BEGIN
        CREATE DATABASE [Utopia];
    END
GO

-- Set SIMPLE recovery
ALTER DATABASE [Utopia]
    SET RECOVERY SIMPLE;
GO

-- Create login if missing
IF NOT EXISTS (SELECT 1
               FROM   sys.server_principals
               WHERE  name = N'passkey_app')
    BEGIN
        CREATE LOGIN [passkey_app]
            WITH PASSWORD = 'P@$$w0rd123!';
    END
GO

USE [Utopia];
GO

-- Create database user if missing
IF NOT EXISTS (SELECT 1
               FROM   sys.database_principals
               WHERE  name = N'passkey_app')
    BEGIN
        CREATE USER [passkey_app] FOR LOGIN [passkey_app];
    END
GO

-- Add db_owner if not already a member
IF IS_ROLEMEMBER(N'db_owner', N'passkey_app') <> 1
    BEGIN
        ALTER ROLE [db_owner] ADD MEMBER [passkey_app];
    END
GO
