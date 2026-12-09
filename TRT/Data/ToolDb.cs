using System.Data;
using System.Data.SqlClient;

namespace TRT;

/// <summary>
/// 刀具库 —— SQL Server LocalDB 存储。
///
/// 为什么用 LocalDB：
///   · System.Data.SqlClient 是 .NET Framework 自带的，不需要任何 NuGet 包
///   · 不需要单独安装服务，随用随起
///   · 换机器只要装了 SQL Server 或 LocalDB 就能用（T-SQL 完全兼容）
///
/// 库位置：LocalDB 实例 (localdb)\MSSQLLocalDB 内的数据库 TrtToolLib
///
/// 表结构演进：
///   v1  只有几何字段（Name/Type/Diameter/Corner/FluteLength/EffectiveLength/Note）
///   v2  增加工艺字段（刀号/补正号/转速/进给/下刀/快移/线速度/每齿/每刀深度/材料）
///       迁移用 IF COL_LENGTH(...) IS NULL 幂等 ALTER，不动现有数据，可重复执行
/// </summary>
internal static class ToolDb
{
    public const string InstanceName = @"(localdb)\MSSQLLocalDB";
    public const string DatabaseName = "TrtToolLib";

    public static string LastError { get; private set; } = "";

    private static string MasterConn =>
        $"Server={InstanceName};Integrated Security=True;Database=master;Connect Timeout=20;";

    private static string AppConn =>
        $"Server={InstanceName};Integrated Security=True;Database={DatabaseName};Connect Timeout=20;";

    // ------------------------------------------------------------------
    // 初始化：建库、建表、迁移
    // ------------------------------------------------------------------
    public static bool EnsureCreated()
    {
        try
        {
            // 1) 建库
            using (var conn = new SqlConnection(MasterConn))
            {
                conn.Open();
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText =
                        $"IF DB_ID(N'{DatabaseName}') IS NULL CREATE DATABASE [{DatabaseName}];";
                    cmd.ExecuteNonQuery();
                }
            }

            // 2) 建表（全新库）+ 迁移（老库补列）
            bool tableExisted;
            bool tapExisted;
            bool tapParamExisted;

            using (var conn = new SqlConnection(AppConn))
            {
                conn.Open();

                // ★ 先判断表是否存在，决定稍后要不要灌默认刀具
                tableExisted = TableExists(conn, "Tools");

                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = @"
IF OBJECT_ID(N'dbo.Tools', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Tools
    (
        Id              INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Tools PRIMARY KEY,
        Name            NVARCHAR(64)  NOT NULL,
        Type            NVARCHAR(16)  NOT NULL CONSTRAINT DF_Tools_Type DEFAULT N'平底',
        Diameter        FLOAT         NOT NULL CONSTRAINT DF_Tools_Dia  DEFAULT 6,
        Corner          FLOAT         NOT NULL CONSTRAINT DF_Tools_Cor  DEFAULT 0,
        FluteLength     FLOAT         NOT NULL CONSTRAINT DF_Tools_Fl   DEFAULT 20,
        EffectiveLength FLOAT         NOT NULL CONSTRAINT DF_Tools_El   DEFAULT 40,
        NeckDia         FLOAT         NULL,
    Flutes          FLOAT         NULL,
        Note            NVARCHAR(256) NULL,

        ToolNo          NVARCHAR(16)  NULL,
        OffsetNo        NVARCHAR(16)  NULL,
        Material        NVARCHAR(32)  NULL,
        Speed           FLOAT         NULL,
        Feed            FLOAT         NULL,
        Plunge          FLOAT         NULL,
        Rapid           FLOAT         NULL,
        SurfaceSpeed    FLOAT         NULL,
        FeedPerTooth    FLOAT         NULL,
        DepthPerCut     FLOAT         NULL,
        Pitch           FLOAT         NULL,
        PocketNo        INT           NULL,
        PocketName      NVARCHAR(64)  NULL,
        HolderName      NVARCHAR(64)  NULL,

        CreatedAt       DATETIME2     NOT NULL CONSTRAINT DF_Tools_CAt  DEFAULT SYSDATETIME(),
        UpdatedAt       DATETIME2     NOT NULL CONSTRAINT DF_Tools_UAt  DEFAULT SYSDATETIME()
    );

    CREATE UNIQUE INDEX UX_Tools_Name ON dbo.Tools(Name);
END";
                    cmd.ExecuteNonQuery();
                }

                MigrateColumns(conn);

                // ---- 刀槽表（容量归刀槽，不属于刀具）----
                bool pocketsExisted = TableExists(conn, "Pockets");

                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = @"
IF OBJECT_ID(N'dbo.Pockets', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Pockets
    (
        Id        INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Pockets PRIMARY KEY,
        PocketNo  INT           NOT NULL,
        Name      NVARCHAR(64)  NOT NULL,
        Capacity  INT           NOT NULL CONSTRAINT DF_Pockets_Cap DEFAULT 10,
        Note      NVARCHAR(256) NULL,
        CreatedAt DATETIME2     NOT NULL CONSTRAINT DF_Pockets_CAt DEFAULT SYSDATETIME()
    );

    CREATE UNIQUE INDEX UX_Pockets_No ON dbo.Pockets(PocketNo);
END";
                    cmd.ExecuteNonQuery();
                }

                // 首次建刀槽表：按刀具库里已有的刀槽分配自动生成
                if (!pocketsExisted) SeedPocketsFromTools(conn);

                // ---- 丝锥标准表 ----
                tapExisted = TableExists(conn, "TapStandards");

                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = @"
IF OBJECT_ID(N'dbo.TapStandards', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.TapStandards
    (
        Id         INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_TapStandards PRIMARY KEY,
        Name       NVARCHAR(32)  NOT NULL,
        NominalDia FLOAT         NOT NULL,
        Pitch      FLOAT         NOT NULL,
        Standard   NVARCHAR(16)  NULL,
        Category   NVARCHAR(16)  NULL,
        Note       NVARCHAR(128) NULL
    );

    CREATE UNIQUE INDEX UX_TapStandards_Name ON dbo.TapStandards(Name);
END

-- 老库补列 + 回填（幂等）
-- 注意：ALTER 加列后不能在同一批里直接引用该列（编译期会报列名无效），
--       所以用 EXEC() 延迟编译。
IF COL_LENGTH('dbo.TapStandards','Standard') IS NULL
    EXEC('ALTER TABLE dbo.TapStandards ADD Standard NVARCHAR(16) NULL');

IF COL_LENGTH('dbo.TapStandards','Standard') IS NOT NULL
    EXEC('UPDATE dbo.TapStandards SET Standard = N''公制'' WHERE Standard IS NULL');";
                    cmd.ExecuteNonQuery();
                }
            }

            // 首次建丝锥标准表：灌入公制粗牙默认数据
            if (!tapExisted) SaveTapStandards(TapStandardLibrary.Defaults());

            // ---- 丝锥切削参数表 ----
            using (var conn2 = new SqlConnection(AppConn))
            {
                conn2.Open();
                tapParamExisted = TableExists(conn2, "TapParams");

                using (var cmd = conn2.CreateCommand())
                {
                    cmd.CommandText = @"
IF OBJECT_ID(N'dbo.TapParams', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.TapParams
    (
        Id        INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_TapParams PRIMARY KEY,
        Material  NVARCHAR(32)  NOT NULL,
        Hardness  NVARCHAR(16)  NULL,
        ToolType  NVARCHAR(16)  NOT NULL CONSTRAINT DF_TapParams_Typ DEFAULT N'',
        SizeRange NVARCHAR(16)  NOT NULL CONSTRAINT DF_TapParams_Rng DEFAULT N'',
        RpmLow    INT           NOT NULL CONSTRAINT DF_TapParams_RL  DEFAULT 0,
        RpmHigh   INT           NOT NULL CONSTRAINT DF_TapParams_RH  DEFAULT 0,
        FeedLow   FLOAT         NOT NULL CONSTRAINT DF_TapParams_FL  DEFAULT 0,
        FeedHigh  FLOAT         NOT NULL CONSTRAINT DF_TapParams_FH  DEFAULT 0,
        Note      NVARCHAR(128) NULL
    );

    CREATE UNIQUE INDEX UX_TapParams_Key ON dbo.TapParams(Material, ToolType, SizeRange);
END";
                    cmd.ExecuteNonQuery();
                }
            }

            if (!tapParamExisted) SaveTapParams(TapParamLibrary.Defaults());

            // ★ 只在「首次建表」时灌默认刀具。
            //   不能用「表为空」来判断——用户可能故意把刀具库清空，
            //   那样每次启动又会被灌回默认刀（已踩过这个坑）。
            if (!tableExisted) SeedDefaults();
            LastError = "";
            return true;
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            return false;
        }
    }

    /// <summary>
    /// 老库补列（幂等）。
    /// 用 IF COL_LENGTH(...) IS NULL 判断，重复执行安全，不删表不改数据。
    /// </summary>
    private static void MigrateColumns(SqlConnection conn)
    {
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = @"
IF COL_LENGTH('dbo.Tools','ToolNo')       IS NULL ALTER TABLE dbo.Tools ADD ToolNo       NVARCHAR(16) NULL;IF COL_LENGTH('dbo.Tools','OffsetNo')     IS NULL ALTER TABLE dbo.Tools ADD OffsetNo     NVARCHAR(16) NULL;
IF COL_LENGTH('dbo.Tools','Material')     IS NULL ALTER TABLE dbo.Tools ADD Material     NVARCHAR(32) NULL;
IF COL_LENGTH('dbo.Tools','Speed')        IS NULL ALTER TABLE dbo.Tools ADD Speed        FLOAT NULL;
IF COL_LENGTH('dbo.Tools','Feed')         IS NULL ALTER TABLE dbo.Tools ADD Feed         FLOAT NULL;
IF COL_LENGTH('dbo.Tools','Plunge')       IS NULL ALTER TABLE dbo.Tools ADD Plunge       FLOAT NULL;
IF COL_LENGTH('dbo.Tools','Rapid')        IS NULL ALTER TABLE dbo.Tools ADD Rapid        FLOAT NULL;
IF COL_LENGTH('dbo.Tools','SurfaceSpeed') IS NULL ALTER TABLE dbo.Tools ADD SurfaceSpeed FLOAT NULL;
IF COL_LENGTH('dbo.Tools','FeedPerTooth') IS NULL ALTER TABLE dbo.Tools ADD FeedPerTooth FLOAT NULL;
IF COL_LENGTH('dbo.Tools','DepthPerCut')  IS NULL ALTER TABLE dbo.Tools ADD DepthPerCut  FLOAT NULL;
IF COL_LENGTH('dbo.Tools','Pitch')        IS NULL ALTER TABLE dbo.Tools ADD Pitch        FLOAT NULL;
IF COL_LENGTH('dbo.Tools','NeckDia')      IS NULL ALTER TABLE dbo.Tools ADD NeckDia      FLOAT NULL;
IF COL_LENGTH('dbo.Tools','Flutes')       IS NULL ALTER TABLE dbo.Tools ADD Flutes       FLOAT NULL;
IF COL_LENGTH('dbo.Tools','PocketNo')     IS NULL ALTER TABLE dbo.Tools ADD PocketNo     INT NULL;
IF COL_LENGTH('dbo.Tools','PocketName')   IS NULL ALTER TABLE dbo.Tools ADD PocketName   NVARCHAR(64) NULL;
IF COL_LENGTH('dbo.Tools','HolderName')   IS NULL ALTER TABLE dbo.Tools ADD HolderName   NVARCHAR(64) NULL;
";
            cmd.ExecuteNonQuery();
        }
    }

    /// <summary>表是否已存在</summary>
    private static bool TableExists(SqlConnection conn, string table)
    {
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText =
                "SELECT CASE WHEN OBJECT_ID(N'dbo.' + @t, N'U') IS NULL THEN 0 ELSE 1 END;";
            cmd.Parameters.Add("@t", SqlDbType.NVarChar, 128).Value = table;
            return Convert.ToInt32(cmd.ExecuteScalar()) == 1;
        }
    }

    /// <summary>首次建刀槽表时，按刀具库里已有的 PocketNo 分布生成刀槽记录</summary>
    private static void SeedPocketsFromTools(SqlConnection conn)
    {
        try
        {
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
INSERT INTO dbo.Pockets (PocketNo, Name, Capacity)
SELECT PocketNo,
       ISNULL(MAX(PocketName), CAST(PocketNo AS NVARCHAR(64))),
       COUNT(*)
FROM dbo.Tools
WHERE PocketNo IS NOT NULL
GROUP BY PocketNo;";
                cmd.ExecuteNonQuery();
            }
        }
        catch { }
    }

    /// <summary>库为空时写入默认刀具（仅首次建表时调用）</summary>
    private static void SeedDefaults()
    {
        try
        {
            if (Count() > 0) return;
            SaveChanges(ToolLibrary.Defaults(), new List<int>());
        }
        catch { }
    }

    public static int Count()
    {
        using (var conn = new SqlConnection(AppConn))
        {
            conn.Open();
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT COUNT(*) FROM dbo.Tools;";
                return Convert.ToInt32(cmd.ExecuteScalar());
            }
        }
    }

    /// <summary>刀具库里该刀槽号有几把刀（用作 NX 刀槽的容量）</summary>
    public static int CountByPocket(int pocketNo)
    {
        try
        {
            using (var conn = new SqlConnection(AppConn))
            {
                conn.Open();
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = "SELECT COUNT(*) FROM dbo.Tools WHERE PocketNo = @n;";
                    cmd.Parameters.Add("@n", SqlDbType.Int).Value = pocketNo;
                    return Convert.ToInt32(cmd.ExecuteScalar());
                }
            }
        }
        catch { return 0; }
    }

    // ------------------------------------------------------------------
    // 查询
    // ------------------------------------------------------------------
    private const string SelectColumns = @"
Name, Type, Diameter, Corner, FluteLength, EffectiveLength, Note,
ToolNo, OffsetNo, Material, Speed, Feed, Plunge, Rapid, SurfaceSpeed, FeedPerTooth, DepthPerCut,
PocketNo, PocketName, HolderName, Pitch, NeckDia, Flutes";

    public static List<ToolDef> Load()
    {
        var list = new List<ToolDef>();
        try
        {
            using (var conn = new SqlConnection(AppConn))
            {
                conn.Open();
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = $"SELECT {SelectColumns}, Id FROM dbo.Tools ORDER BY Name;";
                    using (var r = cmd.ExecuteReader())
                    {
                        while (r.Read())
                        {
                            list.Add(new ToolDef
                            {
                                Id = r.GetInt32(23),
                                Name = Str(r, 0),
                                Type = r.IsDBNull(1) ? "平底" : Str(r, 1),
                                Diameter = Num(r, 2) ?? 6,
                                Corner = Num(r, 3) ?? 0,
                                FluteLength = Num(r, 4) ?? 20,
                                EffectiveLength = Num(r, 5) ?? 40,
                                Note = Str(r, 6),
                                ToolNo = Str(r, 7),
                                OffsetNo = Str(r, 8),
                                Material = Str(r, 9),
                                Speed = Num(r, 10),
                                Feed = Num(r, 11),
                                Plunge = Num(r, 12),
                                Rapid = Num(r, 13),
                                SurfaceSpeed = Num(r, 14),
                                FeedPerTooth = Num(r, 15),
                                DepthPerCut = Num(r, 16),
                                PocketNo = Int(r, 17),
                                PocketName = Str(r, 18),
                                HolderName = Str(r, 19),
                                Pitch = Num(r, 20),
                                NeckDia = Num(r, 21),
                                Flutes = Num(r, 22)
                            });
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
        }
        return list;
    }

    private static string Str(SqlDataReader r, int i) => r.IsDBNull(i) ? "" : r.GetString(i);

    private static double? Num(SqlDataReader r, int i) => r.IsDBNull(i) ? (double?)null : r.GetDouble(i);

    private static int? Int(SqlDataReader r, int i) => r.IsDBNull(i) ? (int?)null : r.GetInt32(i);

    // ------------------------------------------------------------------
    // 增量保存：只写变化的行，不整体清空
    // ------------------------------------------------------------------
    /// <summary>
    /// 增量保存：
    ///   · deletedIds 里的行 → DELETE
    ///   · Id &gt; 0 的行       → UPDATE
    ///   · Id == 0 的行      → INSERT（回填新 Id）
    ///
    /// 为什么不 DELETE ALL + INSERT：
    ///   那样任何一个客户端点保存都会把整库覆盖成它内存里的样子，
    ///   同时开两个窗口就会互相覆盖（已实际丢过两次数据）。
    /// </summary>
    public static bool SaveChanges(IEnumerable<ToolDef> tools, ICollection<int> deletedIds)
    {
        try
        {
            using (var conn = new SqlConnection(AppConn))
            {
                conn.Open();

                using (var tran = conn.BeginTransaction())
                {
                    // ---- 1. 删除用户明确删掉的行 ----
                    foreach (int id in deletedIds)
                    {
                        if (id <= 0) continue;

                        using (var del = conn.CreateCommand())
                        {
                            del.Transaction = tran;
                            del.CommandText = "DELETE FROM dbo.Tools WHERE Id = @id;";
                            del.Parameters.Add("@id", SqlDbType.Int).Value = id;
                            del.ExecuteNonQuery();
                        }
                    }

                    // ---- 2. 更新已有 / 插入新增 ----
                    foreach (ToolDef t in tools)
                    {
                        bool isNew = t.Id <= 0;

                        using (var cmd = conn.CreateCommand())
                        {
                            cmd.Transaction = tran;

                            if (isNew)
                            {
                                cmd.CommandText = $@"
INSERT INTO dbo.Tools ({SelectColumns})
VALUES (@n, @t, @d, @c, @fl, @el, @note,
        @toolNo, @offsetNo, @material, @speed, @feed, @plunge, @rapid,
        @surf, @fpt, @dpc, @pocketNo, @pocketName, @holderName, @pitch, @neckDia, @flutes);
SELECT CAST(SCOPE_IDENTITY() AS INT);";
                            }
                            else
                            {
                                cmd.CommandText = @"
UPDATE dbo.Tools SET
    Name = @n, Type = @t, Diameter = @d, Corner = @c,
    FluteLength = @fl, EffectiveLength = @el, Note = @note,
    ToolNo = @toolNo, OffsetNo = @offsetNo, Material = @material,
    Speed = @speed, Feed = @feed, Plunge = @plunge, Rapid = @rapid,
    SurfaceSpeed = @surf, FeedPerTooth = @fpt, DepthPerCut = @dpc,
    PocketNo = @pocketNo, PocketName = @pocketName, HolderName = @holderName,
    Pitch = @pitch, NeckDia = @neckDia, Flutes = @flutes,
    UpdatedAt = SYSDATETIME()
WHERE Id = @id;";
                                cmd.Parameters.Add("@id", SqlDbType.Int).Value = t.Id;
                            }

                            AddToolParams(cmd, t);

                            if (isNew)
                            {
                                object? v = cmd.ExecuteScalar();
                                if (v != null && v != DBNull.Value) t.Id = Convert.ToInt32(v);
                            }
                            else
                            {
                                cmd.ExecuteNonQuery();
                            }
                        }
                    }

                    tran.Commit();
                }
            }

            LastError = "";
            return true;
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            return false;
        }
    }

    /// <summary>给命令挂上刀具的全部参数（INSERT / UPDATE 共用）</summary>
    private static void AddToolParams(SqlCommand cmd, ToolDef t)
    {
        cmd.Parameters.Add("@n", SqlDbType.NVarChar, 64).Value = t.Name;
        cmd.Parameters.Add("@t", SqlDbType.NVarChar, 16).Value = t.Type ?? "平底";
        cmd.Parameters.Add("@d", SqlDbType.Float).Value = t.Diameter;
        cmd.Parameters.Add("@c", SqlDbType.Float).Value = t.Corner;
        cmd.Parameters.Add("@fl", SqlDbType.Float).Value = t.FluteLength;
        cmd.Parameters.Add("@el", SqlDbType.Float).Value = t.EffectiveLength;
        cmd.Parameters.Add("@note", SqlDbType.NVarChar, 256).Value = Db(t.Note);

        cmd.Parameters.Add("@toolNo", SqlDbType.NVarChar, 16).Value = Db(t.ToolNo);
        cmd.Parameters.Add("@offsetNo", SqlDbType.NVarChar, 16).Value = Db(t.OffsetNo);
        cmd.Parameters.Add("@material", SqlDbType.NVarChar, 32).Value = Db(t.Material);
        cmd.Parameters.Add("@speed", SqlDbType.Float).Value = Db(t.Speed);
        cmd.Parameters.Add("@feed", SqlDbType.Float).Value = Db(t.Feed);
        cmd.Parameters.Add("@plunge", SqlDbType.Float).Value = Db(t.Plunge);
        cmd.Parameters.Add("@rapid", SqlDbType.Float).Value = Db(t.Rapid);
        cmd.Parameters.Add("@surf", SqlDbType.Float).Value = Db(t.SurfaceSpeed);
        cmd.Parameters.Add("@fpt", SqlDbType.Float).Value = Db(t.FeedPerTooth);
        cmd.Parameters.Add("@dpc", SqlDbType.Float).Value = Db(t.DepthPerCut);
        cmd.Parameters.Add("@pocketNo", SqlDbType.Int).Value = Db(t.PocketNo);
        cmd.Parameters.Add("@pocketName", SqlDbType.NVarChar, 64).Value = Db(t.PocketName);
        cmd.Parameters.Add("@holderName", SqlDbType.NVarChar, 64).Value = Db(t.HolderName);
        cmd.Parameters.Add("@pitch", SqlDbType.Float).Value = Db(t.Pitch);
        cmd.Parameters.Add("@neckDia", SqlDbType.Float).Value = Db(t.NeckDia);
        cmd.Parameters.Add("@flutes", SqlDbType.Float).Value = Db(t.Flutes);
    }
    private static object Db(string s) =>
        string.IsNullOrWhiteSpace(s) ? DBNull.Value : s;

    private static object Db(double? d) =>
        d.HasValue ? (object)d.Value : DBNull.Value;

    private static object Db(int? i) =>
        i.HasValue ? (object)i.Value : DBNull.Value;

    /// <summary>连接字符串（诊断用，不含密码）</summary>
    public static string Describe() => AppConn;

    // ==================================================================
    // 刀槽
    // ==================================================================
    public static List<PocketDef> LoadPockets()
    {
        var list = new List<PocketDef>();
        try
        {
            using (var conn = new SqlConnection(AppConn))
            {
                conn.Open();
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText =
                        "SELECT PocketNo, Name, Capacity, Note FROM dbo.Pockets ORDER BY PocketNo;";
                    using (var r = cmd.ExecuteReader())
                    {
                        while (r.Read())
                        {
                            list.Add(new PocketDef
                            {
                                PocketNo = r.GetInt32(0),
                                Name = Str(r, 1),
                                Capacity = r.IsDBNull(2) ? 10 : r.GetInt32(2),
                                Note = Str(r, 3)
                            });
                        }
                    }
                }
            }
        }
        catch (Exception ex) { LastError = ex.Message; }
        return list;
    }

    public static bool SavePockets(IEnumerable<PocketDef> pockets)
    {
        try
        {
            using (var conn = new SqlConnection(AppConn))
            {
                conn.Open();
                using (var tran = conn.BeginTransaction())
                {
                    using (var del = conn.CreateCommand())
                    {
                        del.Transaction = tran;
                        del.CommandText = "DELETE FROM dbo.Pockets;";
                        del.ExecuteNonQuery();
                    }

                    foreach (PocketDef p in pockets)
                    {
                        using (var ins = conn.CreateCommand())
                        {
                            ins.Transaction = tran;
                            ins.CommandText = @"
INSERT INTO dbo.Pockets (PocketNo, Name, Capacity, Note)
VALUES (@no, @name, @cap, @note);";
                            ins.Parameters.Add("@no", SqlDbType.Int).Value = p.PocketNo;
                            ins.Parameters.Add("@name", SqlDbType.NVarChar, 64).Value = p.Name ?? "";
                            ins.Parameters.Add("@cap", SqlDbType.Int).Value = p.Capacity;
                            ins.Parameters.Add("@note", SqlDbType.NVarChar, 256).Value = Db(p.Note);
                            ins.ExecuteNonQuery();
                        }
                    }

                    tran.Commit();
                }
            }
            LastError = "";
            return true;
        }
        catch (Exception ex) { LastError = ex.Message; return false; }
    }

    /// <summary>按刀槽号查容量；查不到返回 0</summary>
    public static int GetPocketCapacity(int pocketNo)
    {
        try
        {
            using (var conn = new SqlConnection(AppConn))
            {
                conn.Open();
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = "SELECT Capacity FROM dbo.Pockets WHERE PocketNo = @n;";
                    cmd.Parameters.Add("@n", SqlDbType.Int).Value = pocketNo;

                    object? v = cmd.ExecuteScalar();
                    return v == null || v == DBNull.Value ? 0 : Convert.ToInt32(v);
                }
            }
        }
        catch { return 0; }
    }

    // ==================================================================
    // 丝锥标准
    // ==================================================================
    public static List<TapStandardDef> LoadTapStandards()
    {
        var list = new List<TapStandardDef>();
        try
        {
            using (var conn = new SqlConnection(AppConn))
            {
                conn.Open();
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = @"
SELECT Name, NominalDia, Pitch, Standard, Category, Note, PilotDia
FROM dbo.TapStandards
ORDER BY Standard, Category, NominalDia, Pitch;";
                    using (var r = cmd.ExecuteReader())
                    {
                        while (r.Read())
                        {
                            list.Add(new TapStandardDef
                            {
                                Name = Str(r, 0),
                                NominalDia = Num(r, 1) ?? 0,
                                Pitch = Num(r, 2) ?? 0,
                                Standard = Str(r, 3),
                                Category = Str(r, 4),
                                Note = Str(r, 5),
                                PilotDia = Num(r, 6)
                            });
                        }
                    }
                }
            }
        }
        catch (Exception ex) { LastError = ex.Message; }
        return list;
    }

    public static bool SaveTapStandards(IEnumerable<TapStandardDef> items)
    {
        try
        {
            using (var conn = new SqlConnection(AppConn))
            {
                conn.Open();
                using (var tran = conn.BeginTransaction())
                {
                    using (var del = conn.CreateCommand())
                    {
                        del.Transaction = tran;
                        del.CommandText = "DELETE FROM dbo.TapStandards;";
                        del.ExecuteNonQuery();
                    }

                    foreach (TapStandardDef t in items)
                    {
                        using (var ins = conn.CreateCommand())
                        {
                            ins.Transaction = tran;
                            ins.CommandText = @"
INSERT INTO dbo.TapStandards (Name, NominalDia, Pitch, Standard, Category, Note, PilotDia)
VALUES (@n, @dia, @p, @std, @cat, @note, @pilot);";
                            ins.Parameters.Add("@n", SqlDbType.NVarChar, 32).Value = t.Name ?? "";
                            ins.Parameters.Add("@dia", SqlDbType.Float).Value = t.NominalDia;
                            ins.Parameters.Add("@p", SqlDbType.Float).Value = t.Pitch;
                            ins.Parameters.Add("@std", SqlDbType.NVarChar, 16).Value = Db(t.Standard);
                            ins.Parameters.Add("@cat", SqlDbType.NVarChar, 16).Value = Db(t.Category);
                            ins.Parameters.Add("@note", SqlDbType.NVarChar, 128).Value = Db(t.Note);
                            ins.Parameters.Add("@pilot", SqlDbType.Float).Value = Db(t.PilotDia);
                            ins.ExecuteNonQuery();
                        }
                    }

                    tran.Commit();
                }
            }
            LastError = "";
            return true;
        }
        catch (Exception ex) { LastError = ex.Message; return false; }
    }

    /// <summary>
    /// 按公称直径查标准螺距（丝锥建刀时用）。
    /// 多个匹配时取「粗牙」优先、其次螺距最小的。查不到返回 0。
    /// </summary>
    public static double GetTapPitch(double diameter)
    {
        try
        {
            using (var conn = new SqlConnection(AppConn))
            {
                conn.Open();
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = @"
SELECT TOP 1 Pitch
FROM dbo.TapStandards
WHERE ABS(NominalDia - @dia) < 0.01
ORDER BY CASE WHEN Standard = N'公制' THEN 0 ELSE 1 END,
         CASE WHEN Category = N'粗牙' THEN 0 ELSE 1 END,
         Pitch;";
                    cmd.Parameters.Add("@dia", SqlDbType.Float).Value = diameter;

                    object? v = cmd.ExecuteScalar();
                    return v == null || v == DBNull.Value ? 0 : Convert.ToDouble(v);
                }
            }
        }
        catch { return 0; }
    }

    // ==================================================================
    // 丝锥切削参数（材料 + 类型 + 规格段 → 转速/进给）
    // ==================================================================
    public static List<TapParamDef> LoadTapParams()
    {
        var list = new List<TapParamDef>();
        try
        {
            using (var conn = new SqlConnection(AppConn))
            {
                conn.Open();
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = @"
SELECT Material, Hardness, ToolType, SizeRange, RpmLow, RpmHigh, FeedLow, FeedHigh, Note
FROM dbo.TapParams
ORDER BY Material, ToolType, SizeRange;";
                    using (var r = cmd.ExecuteReader())
                    {
                        while (r.Read())
                        {
                            list.Add(new TapParamDef
                            {
                                Material = Str(r, 0),
                                Hardness = Str(r, 1),
                                ToolType = Str(r, 2),
                                SizeRange = Str(r, 3),
                                RpmLow = r.IsDBNull(4) ? 0 : r.GetInt32(4),
                                RpmHigh = r.IsDBNull(5) ? 0 : r.GetInt32(5),
                                FeedLow = Num(r, 6) ?? 0,
                                FeedHigh = Num(r, 7) ?? 0,
                                Note = Str(r, 8)
                            });
                        }
                    }
                }
            }
        }
        catch (Exception ex) { LastError = ex.Message; }
        return list;
    }

    public static bool SaveTapParams(IEnumerable<TapParamDef> items)
    {
        try
        {
            using (var conn = new SqlConnection(AppConn))
            {
                conn.Open();
                using (var tran = conn.BeginTransaction())
                {
                    using (var del = conn.CreateCommand())
                    {
                        del.Transaction = tran;
                        del.CommandText = "DELETE FROM dbo.TapParams;";
                        del.ExecuteNonQuery();
                    }

                    foreach (TapParamDef t in items)
                    {
                        using (var ins = conn.CreateCommand())
                        {
                            ins.Transaction = tran;
                            ins.CommandText = @"
INSERT INTO dbo.TapParams
    (Material, Hardness, ToolType, SizeRange, RpmLow, RpmHigh, FeedLow, FeedHigh, Note)
VALUES (@mat, @hard, @typ, @rng, @rl, @rh, @fl, @fh, @note);";
                            ins.Parameters.Add("@mat", SqlDbType.NVarChar, 32).Value = t.Material ?? "";
                            ins.Parameters.Add("@hard", SqlDbType.NVarChar, 16).Value = Db(t.Hardness);
                            ins.Parameters.Add("@typ", SqlDbType.NVarChar, 16).Value = t.ToolType ?? "";
                            ins.Parameters.Add("@rng", SqlDbType.NVarChar, 16).Value = t.SizeRange ?? "";
                            ins.Parameters.Add("@rl", SqlDbType.Int).Value = t.RpmLow;
                            ins.Parameters.Add("@rh", SqlDbType.Int).Value = t.RpmHigh;
                            ins.Parameters.Add("@fl", SqlDbType.Float).Value = t.FeedLow;
                            ins.Parameters.Add("@fh", SqlDbType.Float).Value = t.FeedHigh;
                            ins.Parameters.Add("@note", SqlDbType.NVarChar, 128).Value = Db(t.Note);
                            ins.ExecuteNonQuery();
                        }
                    }

                    tran.Commit();
                }
            }
            LastError = "";
            return true;
        }
        catch (Exception ex) { LastError = ex.Message; return false; }
    }

    /// <summary>
    /// 按「材料 + 公称直径 + 丝锥类型」查推荐切削参数。
    /// 材料做包含匹配（如「钢」能匹配「中碳钢（45#）」），匹配不到就用中碳钢兜底。
    /// 查不到返回 null。
    /// </summary>
    public static TapParamDef? FindTapParam(string material, double dia, string toolType)
    {
        List<TapParamDef> all = LoadTapParams();
        if (all.Count == 0) return null;

        // 1. 先筛材料
        IEnumerable<TapParamDef> byMat = all;
        if (!string.IsNullOrWhiteSpace(material))
            byMat = all.Where(p => p.Material.Contains(material));

        if (!byMat.Any())
            byMat = all.Where(p => p.Material.Contains("中碳钢"));
        if (!byMat.Any())
            byMat = all;

        // 2. 再筛直径落在规格段内
        var byDia = byMat.Where(p => InRange(p.SizeRange, dia)).ToList();
        if (byDia.Count == 0) byDia = byMat.ToList();

        // 3. 类型优先（硬质合金 / 高速钢）
        if (!string.IsNullOrWhiteSpace(toolType))
        {
            var byTyp = byDia.Where(p => p.ToolType.Contains(toolType)).ToList();
            if (byTyp.Count > 0) byDia = byTyp;
        }

        return byDia.FirstOrDefault();
    }

    /// <summary>判断直径是否落在 "M3-M6" 这样的规格段里</summary>
    private static bool InRange(string sizeRange, double dia)
    {
        if (string.IsNullOrWhiteSpace(sizeRange)) return false;

        string s = sizeRange.Replace("M", "").Replace(" ", "");
        string[] parts = s.Split('-');
        if (parts.Length != 2) return false;

        if (!double.TryParse(parts[0], out double lo)) return false;
        if (!double.TryParse(parts[1], out double hi)) return false;

        return dia >= lo - 0.001 && dia <= hi + 0.001;
    }
}
