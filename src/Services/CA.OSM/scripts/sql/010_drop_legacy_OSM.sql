-- CA.OSM: retire legacy tables. Idempotent. Run on each tenant business database.

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;

-- Subscriber data was copied by 004-006. Legacy execution tables are replaced by CA.OSM.Execution.
IF COL_LENGTH(N'dbo.tbl_OSM_NotificationBatch', N'CursorStartId') IS NOT NULL DROP TABLE dbo.tbl_OSM_NotificationBatch;
IF COL_LENGTH(N'dbo.tbl_OSM_NotificationDelivery', N'IDBatch') IS NOT NULL DROP TABLE dbo.tbl_OSM_NotificationDelivery;
IF COL_LENGTH(N'dbo.tbl_OSM_NotificationInbox', N'IDNotification') IS NOT NULL DROP TABLE dbo.tbl_OSM_NotificationInbox;
IF COL_LENGTH(N'dbo.tbl_OSM_Notification', N'RequestId') IS NOT NULL DROP TABLE dbo.tbl_OSM_Notification;
IF COL_LENGTH(N'dbo.tbl_OSM_InboxMessage', N'IdempotencyKey') IS NOT NULL DROP TABLE dbo.tbl_OSM_InboxMessage;
IF COL_LENGTH(N'dbo.tbl_OSM_UserDevice', N'IDUserSubscription') IS NOT NULL DROP TABLE dbo.tbl_OSM_UserDevice;
IF COL_LENGTH(N'dbo.tbl_OSM_UserSubscriptionDetail', N'IDUserSubscription') IS NOT NULL DROP TABLE dbo.tbl_OSM_UserSubscriptionDetail;
IF COL_LENGTH(N'dbo.tbl_OSM_UserSubscription', N'PreferredLang') IS NOT NULL DROP TABLE dbo.tbl_OSM_UserSubscription;
IF OBJECT_ID(N'dbo.tbl_OSM_NotificationReceiverDevice', N'U') IS NOT NULL DROP TABLE dbo.tbl_OSM_NotificationReceiverDevice;
IF OBJECT_ID(N'dbo.tbl_OSM_NotificationReceiver', N'U') IS NOT NULL DROP TABLE dbo.tbl_OSM_NotificationReceiver;
IF EXISTS (SELECT 1 FROM sys.partition_schemes WHERE name = N'PS_OSM_Delivery_Month') AND OBJECT_ID(N'dbo.tbl_OSM_NotificationDelivery', N'U') IS NULL
    DROP PARTITION SCHEME PS_OSM_Delivery_Month;
IF EXISTS (SELECT 1 FROM sys.partition_functions WHERE name = N'PF_OSM_Delivery_Month') AND OBJECT_ID(N'dbo.tbl_OSM_NotificationDelivery', N'U') IS NULL
    DROP PARTITION FUNCTION PF_OSM_Delivery_Month;
