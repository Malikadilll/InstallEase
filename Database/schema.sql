IF OBJECT_ID('Users') IS NULL BEGIN
CREATE TABLE Users(Id int identity primary key,Name nvarchar(120) not null,Email nvarchar(200) unique not null,PasswordHash nvarchar(500) not null,Role varchar(20) not null,Active bit not null default 1);
CREATE TABLE CustomerProfiles(Id int identity primary key,UserId int unique references Users(Id),CNIC nvarchar(20),Occupation nvarchar(100),Income decimal(12,2));
CREATE TABLE Addresses(Id int identity primary key,UserId int references Users(Id),Address nvarchar(300),Latitude decimal(9,6),Longitude decimal(9,6));
CREATE TABLE Shops(Id int identity primary key,OwnerId int references Users(Id),Name nvarchar(120),Address nvarchar(300),Latitude decimal(9,6),Longitude decimal(9,6),Status varchar(20) default 'Pending');
CREATE TABLE Categories(Id int identity primary key,Name nvarchar(100) unique);
CREATE TABLE Products(Id int identity primary key,ShopId int references Shops(Id),CategoryId int references Categories(Id),Name nvarchar(120),Description nvarchar(500),Price decimal(12,2) check(Price>0),Stock int check(Stock>=0),ConditionType varchar(20) default 'New',Grade varchar(1) default 'A',Active bit default 1);
CREATE TABLE ConditionAssessments(Id int identity primary key,ProductId int references Products(Id),Grade varchar(1),Reason nvarchar(500),AiGrade varchar(1) null,AiConfidence decimal(5,4) null,CreatedAt datetime2 null default sysutcdatetime());
CREATE TABLE PricingRules(Id int identity primary key,CategoryId int references Categories(Id),Grade varchar(1),Factor decimal(5,2),AgeFactor decimal(5,2));
CREATE TABLE InstallmentRules(Id int identity primary key,ShopId int references Shops(Id),Months int check(Months in(3,6,9,12)),DownPercent decimal(5,2),MarkupPercent decimal(5,2));
CREATE TABLE InstallmentRequests(Id int identity primary key,UserId int references Users(Id),ProductId int references Products(Id),AddressId int references Addresses(Id),Months int,DownPayment decimal(12,2),Total decimal(12,2),Status varchar(20) default 'Pending',Note nvarchar(500) default '');
CREATE TABLE Orders(Id int identity primary key,RequestId int unique references InstallmentRequests(Id),Status varchar(30) default 'Awaiting delivery');
CREATE TABLE InstallmentSchedules(Id int identity primary key,OrderId int references Orders(Id),Number int,Amount decimal(12,2),DueDate date,Status varchar(20) default 'Due');
CREATE TABLE CashCollections(Id int identity primary key,ScheduleId int references InstallmentSchedules(Id),Amount decimal(12,2) check(Amount>0),Receipt uniqueidentifier default newid(),Status varchar(20) default 'Pending',CreatedAt datetime2 default sysutcdatetime());
CREATE TABLE Notifications(Id int identity primary key,UserId int references Users(Id),Message nvarchar(500),IsRead bit default 0);
CREATE TABLE Reviews(Id int identity primary key,UserId int references Users(Id),ProductId int references Products(Id),Rating int check(Rating between 1 and 5),Comment nvarchar(500));
CREATE TABLE SupportTickets(Id int identity primary key,UserId int references Users(Id),Subject nvarchar(120),Message nvarchar(500),Status varchar(20) default 'Open');
CREATE TABLE AgentConversations(Id int identity primary key,UserId int references Users(Id),Message nvarchar(500),Reply nvarchar(max));
INSERT Categories(Name) VALUES('Laptops'),('Mobile phones'),('Appliances'),('Furniture');
END;
-- AI condition grading (added later): safe to run on existing databases.
IF COL_LENGTH('ConditionAssessments','AiGrade') IS NULL EXEC('ALTER TABLE ConditionAssessments ADD AiGrade varchar(1) null,AiConfidence decimal(5,4) null,CreatedAt datetime2 null default sysutcdatetime()');
IF OBJECT_ID('ProductImages') IS NULL CREATE TABLE ProductImages(Id int identity primary key,ProductId int not null references Products(Id),Path nvarchar(300) not null,AiGrade varchar(1) null,PA decimal(5,4) null,PB decimal(5,4) null,PC decimal(5,4) null,PD decimal(5,4) null,CreatedAt datetime2 not null default sysutcdatetime());
-- ---------- Proposal features (added later): every statement is safe to re-run on an existing database. ----------
IF COL_LENGTH('Users','Phone') IS NULL EXEC('ALTER TABLE Users ADD Phone nvarchar(20) null, CreatedAt datetime2 not null CONSTRAINT DF_Users_CreatedAt DEFAULT sysutcdatetime()');
IF COL_LENGTH('Shops','Phone') IS NULL EXEC('ALTER TABLE Shops ADD Phone nvarchar(20) null');
IF COL_LENGTH('InstallmentRequests','CreatedAt') IS NULL EXEC('ALTER TABLE InstallmentRequests ADD CreatedAt datetime2 not null CONSTRAINT DF_Requests_CreatedAt DEFAULT sysutcdatetime(), DecidedAt datetime2 null');
IF COL_LENGTH('Orders','CreatedAt') IS NULL EXEC('ALTER TABLE Orders ADD CreatedAt datetime2 not null CONSTRAINT DF_Orders_CreatedAt DEFAULT sysutcdatetime(), UpdatedAt datetime2 null');
IF COL_LENGTH('Notifications','CreatedAt') IS NULL EXEC('ALTER TABLE Notifications ADD CreatedAt datetime2 not null CONSTRAINT DF_Notifications_CreatedAt DEFAULT sysutcdatetime(), Link nvarchar(200) null, RefKey nvarchar(100) null');
IF COL_LENGTH('Reviews','CreatedAt') IS NULL EXEC('ALTER TABLE Reviews ADD CreatedAt datetime2 not null CONSTRAINT DF_Reviews_CreatedAt DEFAULT sysutcdatetime(), Hidden bit not null CONSTRAINT DF_Reviews_Hidden DEFAULT 0');
IF OBJECT_ID('PasswordResets') IS NULL CREATE TABLE PasswordResets(Id int identity primary key,UserId int not null references Users(Id),TokenHash char(64) not null,ExpiresAt datetime2 not null,UsedAt datetime2 null,CreatedAt datetime2 not null default sysutcdatetime());
IF OBJECT_ID('Announcements') IS NULL CREATE TABLE Announcements(Id int identity primary key,CreatedBy int not null references Users(Id),Audience varchar(20) not null,Message nvarchar(500) not null,Recipients int not null,CreatedAt datetime2 not null default sysutcdatetime());
-- Indexes for the common searches and joins.
IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE name='IX_Products_Shop') CREATE INDEX IX_Products_Shop ON Products(ShopId,Active);
IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE name='IX_Products_Category') CREATE INDEX IX_Products_Category ON Products(CategoryId,Price);
IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE name='IX_Requests_User') CREATE INDEX IX_Requests_User ON InstallmentRequests(UserId,Status);
IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE name='IX_Requests_Product') CREATE INDEX IX_Requests_Product ON InstallmentRequests(ProductId,Status);
IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE name='IX_Schedules_Order') CREATE INDEX IX_Schedules_Order ON InstallmentSchedules(OrderId,Number);
IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE name='IX_Schedules_Due') CREATE INDEX IX_Schedules_Due ON InstallmentSchedules(DueDate,Status);
IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE name='IX_Cash_Schedule') CREATE INDEX IX_Cash_Schedule ON CashCollections(ScheduleId,Status);
IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE name='IX_Notifications_User') CREATE INDEX IX_Notifications_User ON Notifications(UserId,IsRead);
IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE name='UX_Notifications_RefKey') EXEC('CREATE UNIQUE INDEX UX_Notifications_RefKey ON Notifications(UserId,RefKey) WHERE RefKey IS NOT NULL');
IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE name='UX_Reviews_UserProduct') CREATE UNIQUE INDEX UX_Reviews_UserProduct ON Reviews(UserId,ProductId);
IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE name='IX_Images_Product') CREATE INDEX IX_Images_Product ON ProductImages(ProductId);
-- Requests decided before DecidedAt existed: use the order's creation time (approved) so reports count them.
IF EXISTS(SELECT 1 FROM InstallmentRequests WHERE DecidedAt IS NULL AND Status<>'Pending') EXEC('UPDATE r SET DecidedAt=COALESCE(o.CreatedAt,r.CreatedAt) FROM InstallmentRequests r LEFT JOIN Orders o ON o.RequestId=r.Id WHERE r.DecidedAt IS NULL AND r.Status<>''Pending''');
