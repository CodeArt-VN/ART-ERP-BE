-- CA.OSM: Clean up legacy tables that are no longer needed after redesign
-- Idempotent script - checks if table exists before dropping

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;

-- Drop legacy inbox message table (replaced by OutboxEvent pattern)
IF OBJECT_ID(N'dbo.tbl_OSM_InboxMessage', N'U') IS NOT NULL
BEGIN
    PRINT 'Dropping legacy table tbl_OSM_InboxMessage...';
    DROP TABLE dbo.tbl_OSM_InboxMessage;
END

-- Drop legacy user device table (replaced by tbl_OSM_DeviceEndpoint)
IF OBJECT_ID(N'dbo.tbl_OSM_UserDevice', N'U') IS NOT NULL
BEGIN
    PRINT 'Dropping legacy table tbl_OSM_UserDevice...';
    DROP TABLE dbo.tbl_OSM_UserDevice;
END

-- Drop legacy subscription detail table (replaced by tbl_OSM_SubscriberPref)
IF OBJECT_ID(N'dbo.tbl_OSM_UserSubscriptionDetail', N'U') IS NOT NULL
BEGIN
    PRINT 'Dropping legacy table tbl_OSM_UserSubscriptionDetail...';
    DROP TABLE dbo.tbl_OSM_UserSubscriptionDetail;
END

-- Drop legacy subscription table (replaced by tbl_OSM_Subscriber)
IF OBJECT_ID(N'dbo.tbl_OSM_UserSubscription', N'U') IS NOT NULL
BEGIN
    PRINT 'Dropping legacy table tbl_OSM_UserSubscription...';
    DROP TABLE dbo.tbl_OSM_UserSubscription;
END

-- Drop legacy notification receiver device table (replaced by tbl_OSM_DeviceEndpoint)
IF OBJECT_ID(N'dbo.tbl_OSM_NotificationReceiverDevice', N'U') IS NOT NULL
BEGIN
    PRINT 'Dropping legacy table tbl_OSM_NotificationReceiverDevice...';
    DROP TABLE dbo.tbl_OSM_NotificationReceiverDevice;
END

-- Drop legacy notification receiver table (replaced by new subscriber model)
IF OBJECT_ID(N'dbo.tbl_OSM_NotificationReceiver', N'U') IS NOT NULL
BEGIN
    PRINT 'Dropping legacy table tbl_OSM_NotificationReceiver...';
    DROP TABLE dbo.tbl_OSM_NotificationReceiver;
END

-- Drop legacy notification table (replaced by tbl_OSM_Campaign pattern)
IF OBJECT_ID(N'dbo.tbl_OSM_Notification', N'U') IS NOT NULL
BEGIN
    PRINT 'Dropping legacy table tbl_OSM_Notification...';
    DROP TABLE dbo.tbl_OSM_Notification;
END

-- Drop legacy notification batch table (replaced by tbl_OSM_ExecBatch)
IF OBJECT_ID(N'dbo.tbl_OSM_NotificationBatch', N'U') IS NOT NULL
BEGIN
    PRINT 'Dropping legacy table tbl_OSM_NotificationBatch...';
    DROP TABLE dbo.tbl_OSM_NotificationBatch;
END

-- Drop legacy notification delivery table (replaced by tbl_OSM_ExecDelivery)
IF OBJECT_ID(N'dbo.tbl_OSM_NotificationDelivery', N'U') IS NOT NULL
BEGIN
    PRINT 'Dropping legacy table tbl_OSM_NotificationDelivery...';
    DROP TABLE dbo.tbl_OSM_NotificationDelivery;
END

-- Drop legacy notification inbox table (replaced by tbl_OSM_InAppInbox)
IF OBJECT_ID(N'dbo.tbl_OSM_NotificationInbox', N'U') IS NOT NULL
BEGIN
    PRINT 'Dropping legacy table tbl_OSM_NotificationInbox...';
    DROP TABLE dbo.tbl_OSM_NotificationInbox;
END

-- Drop legacy partition scheme (if no longer needed)
IF EXISTS (SELECT 1 FROM sys.partition_schemes WHERE name = N'PS_OSM_Delivery_Month')
BEGIN
    PRINT 'Dropping legacy partition scheme PS_OSM_Delivery_Month...';
    DROP PARTITION SCHEME PS_OSM_Delivery_Month;
END

-- Drop legacy partition function (if no longer needed)
IF EXISTS (SELECT 1 FROM sys.partition_functions WHERE name = N'PF_OSM_Delivery_Month')
BEGIN
    PRINT 'Dropping legacy partition function PF_OSM_Delivery_Month...';
    DROP PARTITION FUNCTION PF_OSM_Delivery_Month;
END

PRINT 'Legacy table cleanup completed.';
