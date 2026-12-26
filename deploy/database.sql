IF OBJECT_ID(N'[__EFMigrationsHistory]') IS NULL
BEGIN
    CREATE TABLE [__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216155627_Iniziale'
)
BEGIN
    CREATE TABLE [HealthSamples] (
        [Id] bigint NOT NULL IDENTITY,
        [Metric] nvarchar(400) NOT NULL,
        [Value] decimal(12,3) NOT NULL,
        [Unit] nvarchar(400) NULL,
        [StartUtc] datetime2 NOT NULL,
        [EndUtc] datetime2 NULL,
        [Source] nvarchar(400) NOT NULL,
        CONSTRAINT [PK_HealthSamples] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216155627_Iniziale'
)
BEGIN
    CREATE TABLE [PlanDays] (
        [Id] int NOT NULL IDENTITY,
        [Date] date NOT NULL,
        [WeekNumber] int NOT NULL,
        [Phase] nvarchar(400) NOT NULL,
        [Title] nvarchar(400) NOT NULL,
        [Notes] nvarchar(2000) NULL,
        [IsDeload] bit NOT NULL,
        [TargetKcal] int NOT NULL,
        [TargetProtein] int NOT NULL,
        [TargetCarbs] int NOT NULL,
        [TargetFat] int NOT NULL,
        [WaterTargetMl] int NOT NULL,
        CONSTRAINT [PK_PlanDays] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216155627_Iniziale'
)
BEGIN
    CREATE TABLE [Settings] (
        [Id] int NOT NULL IDENTITY,
        [DisplayName] nvarchar(400) NOT NULL,
        [PasswordHash] nvarchar(400) NULL,
        [ApiKey] nvarchar(400) NOT NULL,
        [BirthYear] int NOT NULL,
        [HeightCm] int NOT NULL,
        [StartWeightKg] decimal(9,2) NOT NULL,
        [TargetWeightKg] decimal(9,2) NOT NULL,
        [PlanStart] date NOT NULL,
        [RaceDate] date NOT NULL,
        [RaceName] nvarchar(400) NOT NULL,
        CONSTRAINT [PK_Settings] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216155627_Iniziale'
)
BEGIN
    CREATE TABLE [WatchWorkouts] (
        [Id] int NOT NULL IDENTITY,
        [ExternalId] nvarchar(400) NULL,
        [Source] nvarchar(400) NOT NULL,
        [ActivityType] nvarchar(400) NOT NULL,
        [StartUtc] datetime2 NOT NULL,
        [EndUtc] datetime2 NOT NULL,
        [DurationSec] int NOT NULL,
        [ActiveKcal] decimal(9,2) NULL,
        [DistanceKm] decimal(9,2) NULL,
        [AvgHeartRate] int NULL,
        [MaxHeartRate] int NULL,
        [PlanItemId] int NULL,
        [ReceivedAtUtc] datetime2 NOT NULL,
        CONSTRAINT [PK_WatchWorkouts] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216155627_Iniziale'
)
BEGIN
    CREATE TABLE [PlanItems] (
        [Id] int NOT NULL IDENTITY,
        [PlanDayId] int NOT NULL,
        [Type] int NOT NULL,
        [WorkoutKind] int NOT NULL,
        [CheckKind] int NOT NULL,
        [Time] time NOT NULL,
        [Order] int NOT NULL,
        [Title] nvarchar(400) NOT NULL,
        [Subtitle] nvarchar(400) NULL,
        [Instructions] nvarchar(4000) NULL,
        [DurationMin] int NULL,
        [WaterMl] int NULL,
        [Kcal] int NOT NULL,
        [Protein] decimal(9,2) NOT NULL,
        [Carbs] decimal(9,2) NOT NULL,
        [Fat] decimal(9,2) NOT NULL,
        [Status] int NOT NULL,
        [CompletedAtUtc] datetime2 NULL,
        CONSTRAINT [PK_PlanItems] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_PlanItems_PlanDays_PlanDayId] FOREIGN KEY ([PlanDayId]) REFERENCES [PlanDays] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216155627_Iniziale'
)
BEGIN
    CREATE TABLE [WaterLogs] (
        [Id] int NOT NULL IDENTITY,
        [PlanDayId] int NOT NULL,
        [AtUtc] datetime2 NOT NULL,
        [Ml] int NOT NULL,
        CONSTRAINT [PK_WaterLogs] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_WaterLogs_PlanDays_PlanDayId] FOREIGN KEY ([PlanDayId]) REFERENCES [PlanDays] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216155627_Iniziale'
)
BEGIN
    CREATE TABLE [FoodPortions] (
        [Id] int NOT NULL IDENTITY,
        [PlanItemId] int NOT NULL,
        [Order] int NOT NULL,
        [Food] nvarchar(400) NOT NULL,
        [Grams] int NOT NULL,
        [Kcal] int NOT NULL,
        [Protein] decimal(9,2) NOT NULL,
        [Carbs] decimal(9,2) NOT NULL,
        [Fat] decimal(9,2) NOT NULL,
        CONSTRAINT [PK_FoodPortions] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_FoodPortions_PlanItems_PlanItemId] FOREIGN KEY ([PlanItemId]) REFERENCES [PlanItems] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216155627_Iniziale'
)
BEGIN
    CREATE TABLE [ItemReports] (
        [Id] int NOT NULL IDENTITY,
        [PlanItemId] int NOT NULL,
        [CreatedAtUtc] datetime2 NOT NULL,
        [Status] int NOT NULL,
        [Rpe] int NULL,
        [Feeling] int NULL,
        [ActualDurationSec] int NULL,
        [StepsCompleted] int NULL,
        [StepsTotal] int NULL,
        [StepLog] nvarchar(max) NULL,
        [WeightKg] decimal(9,2) NULL,
        [Energy] int NULL,
        [Sleep] int NULL,
        [Hunger] int NULL,
        [Pain] int NULL,
        [Notes] nvarchar(4000) NULL,
        [WatchWorkoutId] int NULL,
        CONSTRAINT [PK_ItemReports] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_ItemReports_PlanItems_PlanItemId] FOREIGN KEY ([PlanItemId]) REFERENCES [PlanItems] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_ItemReports_WatchWorkouts_WatchWorkoutId] FOREIGN KEY ([WatchWorkoutId]) REFERENCES [WatchWorkouts] ([Id]) ON DELETE SET NULL
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216155627_Iniziale'
)
BEGIN
    CREATE TABLE [WorkoutSteps] (
        [Id] int NOT NULL IDENTITY,
        [PlanItemId] int NOT NULL,
        [Order] int NOT NULL,
        [Name] nvarchar(400) NOT NULL,
        [ExerciseKey] nvarchar(400) NOT NULL,
        [Instructions] nvarchar(2000) NULL,
        [DurationSec] int NULL,
        [Reps] nvarchar(400) NULL,
        [Round] int NULL,
        [Rounds] int NULL,
        [Level] nvarchar(400) NULL,
        [Spm] nvarchar(400) NULL,
        [Zone] int NOT NULL,
        [IsRest] bit NOT NULL,
        [Hydration] nvarchar(400) NULL,
        CONSTRAINT [PK_WorkoutSteps] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_WorkoutSteps_PlanItems_PlanItemId] FOREIGN KEY ([PlanItemId]) REFERENCES [PlanItems] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216155627_Iniziale'
)
BEGIN
    CREATE INDEX [IX_FoodPortions_PlanItemId] ON [FoodPortions] ([PlanItemId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216155627_Iniziale'
)
BEGIN
    CREATE INDEX [IX_HealthSamples_Metric_StartUtc] ON [HealthSamples] ([Metric], [StartUtc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216155627_Iniziale'
)
BEGIN
    CREATE UNIQUE INDEX [IX_ItemReports_PlanItemId] ON [ItemReports] ([PlanItemId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216155627_Iniziale'
)
BEGIN
    CREATE INDEX [IX_ItemReports_WatchWorkoutId] ON [ItemReports] ([WatchWorkoutId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216155627_Iniziale'
)
BEGIN
    CREATE UNIQUE INDEX [IX_PlanDays_Date] ON [PlanDays] ([Date]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216155627_Iniziale'
)
BEGIN
    CREATE INDEX [IX_PlanItems_PlanDayId] ON [PlanItems] ([PlanDayId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216155627_Iniziale'
)
BEGIN
    CREATE INDEX [IX_WatchWorkouts_ExternalId] ON [WatchWorkouts] ([ExternalId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216155627_Iniziale'
)
BEGIN
    CREATE INDEX [IX_WatchWorkouts_StartUtc] ON [WatchWorkouts] ([StartUtc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216155627_Iniziale'
)
BEGIN
    CREATE INDEX [IX_WaterLogs_PlanDayId] ON [WaterLogs] ([PlanDayId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216155627_Iniziale'
)
BEGIN
    CREATE INDEX [IX_WorkoutSteps_PlanItemId] ON [WorkoutSteps] ([PlanItemId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216155627_Iniziale'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261216155627_Iniziale', N'10.0.16');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261218125211_Notifiche'
)
BEGIN
    ALTER TABLE [Settings] ADD [NotifyLeadMin] int NOT NULL DEFAULT 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261218125211_Notifiche'
)
BEGIN
    ALTER TABLE [Settings] ADD [VapidPrivateKey] nvarchar(400) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261218125211_Notifiche'
)
BEGIN
    ALTER TABLE [Settings] ADD [VapidPublicKey] nvarchar(400) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261218125211_Notifiche'
)
BEGIN
    ALTER TABLE [PlanItems] ADD [NotifiedAtUtc] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261218125211_Notifiche'
)
BEGIN
    CREATE TABLE [PushDevices] (
        [Id] int NOT NULL IDENTITY,
        [Endpoint] nvarchar(800) NOT NULL,
        [P256dh] nvarchar(400) NOT NULL,
        [Auth] nvarchar(400) NOT NULL,
        [Origin] nvarchar(400) NOT NULL,
        [UserAgent] nvarchar(400) NULL,
        [CreatedUtc] datetime2 NOT NULL,
        [LastSentUtc] datetime2 NULL,
        CONSTRAINT [PK_PushDevices] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261218125211_Notifiche'
)
BEGIN
    CREATE INDEX [IX_PlanItems_NotifiedAtUtc] ON [PlanItems] ([NotifiedAtUtc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261218125211_Notifiche'
)
BEGIN
    CREATE UNIQUE INDEX [IX_PushDevices_Endpoint] ON [PushDevices] ([Endpoint]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261218125211_Notifiche'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261218125211_Notifiche', N'10.0.16');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261218130006_PastiEAttivitaLibere'
)
BEGIN
    ALTER TABLE [Settings] ADD [MenuVersion] int NOT NULL DEFAULT 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261218130006_PastiEAttivitaLibere'
)
BEGIN
    ALTER TABLE [PlanItems] ADD [IsExtra] bit NOT NULL DEFAULT CAST(0 AS bit);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261218130006_PastiEAttivitaLibere'
)
BEGIN
    ALTER TABLE [ItemReports] ADD [ActiveKcal] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261218130006_PastiEAttivitaLibere'
)
BEGIN
    ALTER TABLE [ItemReports] ADD [DistanceKm] decimal(9,2) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261218130006_PastiEAttivitaLibere'
)
BEGIN
    ALTER TABLE [FoodPortions] ADD [OriginalFood] nvarchar(400) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261218130006_PastiEAttivitaLibere'
)
BEGIN
    ALTER TABLE [FoodPortions] ADD [OriginalGrams] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261218130006_PastiEAttivitaLibere'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261218130006_PastiEAttivitaLibere', N'10.0.16');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261226104906_EllitticaSportRicalcolo'
)
BEGIN
    ALTER TABLE [Settings] ADD [LastRecalcJson] nvarchar(max) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261226104906_EllitticaSportRicalcolo'
)
BEGIN
    ALTER TABLE [Settings] ADD [LastRecalcUtc] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261226104906_EllitticaSportRicalcolo'
)
BEGIN
    ALTER TABLE [PlanItems] ADD [Tag] nvarchar(40) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261226104906_EllitticaSportRicalcolo'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261226104906_EllitticaSportRicalcolo', N'10.0.16');
END;

COMMIT;
GO

