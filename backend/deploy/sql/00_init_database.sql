-- ============================================================================
-- TarasolDb — 00_init_database.sql
-- SQL Server 2019+ Initialization (Arabic_100_CI_AS, RCSI, RECOVERY FULL)
-- ============================================================================

IF DB_ID(N'TarasolDb') IS NULL
BEGIN
    CREATE DATABASE [TarasolDb]
        COLLATE Arabic_100_CI_AS;
END
GO

ALTER DATABASE [TarasolDb] SET READ_COMMITTED_SNAPSHOT ON WITH ROLLBACK IMMEDIATE;
GO

ALTER DATABASE [TarasolDb] SET ALLOW_SNAPSHOT_ISOLATION ON;
GO

ALTER DATABASE [TarasolDb] SET RECOVERY FULL;
GO

USE [TarasolDb];
GO

IF NOT EXISTS (SELECT 1 FROM sys.schemas WHERE name = N'iam')     EXEC(N'CREATE SCHEMA [iam]');
IF NOT EXISTS (SELECT 1 FROM sys.schemas WHERE name = N'audit')   EXEC(N'CREATE SCHEMA [audit]');
IF NOT EXISTS (SELECT 1 FROM sys.schemas WHERE name = N'core')    EXEC(N'CREATE SCHEMA [core]');
IF NOT EXISTS (SELECT 1 FROM sys.schemas WHERE name = N'dms')     EXEC(N'CREATE SCHEMA [dms]');
IF NOT EXISTS (SELECT 1 FROM sys.schemas WHERE name = N'config')  EXEC(N'CREATE SCHEMA [config]');
IF NOT EXISTS (SELECT 1 FROM sys.schemas WHERE name = N'reports') EXEC(N'CREATE SCHEMA [reports]');
IF NOT EXISTS (SELECT 1 FROM sys.schemas WHERE name = N'ops')     EXEC(N'CREATE SCHEMA [ops]');
GO
