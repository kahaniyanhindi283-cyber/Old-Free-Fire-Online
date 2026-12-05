using System.Security.Cryptography;
using System.Text;
using FFO.Shared;
using Microsoft.Data.Sqlite;

namespace FFO.Server;

/// <summary>
/// SQLite-backed account + inventory persistence.
/// Passwords are stored as PBKDF2-SHA256 hashes with a per-account salt; plaintext never touches disk.
/// </summary>
public sealed class Accounts : IDisposable
{
    private readonly SqliteConnection _db;
    private readonly object _lock = new();

    public Accounts(string path)
    {
        string dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        _db = new SqliteConnection($"Data Source={path}");
        _db.Open();
        Execute("PRAGMA journal_mode=WAL;");
        Execute("PRAGMA synchronous=NORMAL;");
        Migrate();
    }

    private void Migrate()
    {
        Execute(@"CREATE TABLE IF NOT EXISTS accounts (
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            name TEXT NOT NULL UNIQUE COLLATE NOCASE,
            salt BLOB NOT NULL,
            hash BLOB NOT NULL,
            coins INTEGER NOT NULL DEFAULT 500,
            diamonds INTEGER NOT NULL DEFAULT 0,
            rank_points INTEGER NOT NULL DEFAULT 0,
            matches INTEGER NOT NULL DEFAULT 0,
            wins INTEGER NOT NULL DEFAULT 0,
            kills INTEGER NOT NULL DEFAULT 0,
            created_at INTEGER NOT NULL DEFAULT 0
        );");

        Execute(@"CREATE TABLE IF NOT EXISTS inventory (
            account_id INTEGER NOT NULL,
            item_id TEXT NOT NULL,
            acquired_at INTEGER NOT NULL DEFAULT 0,
            PRIMARY KEY (account_id, item_id)
        );");

        Execute(@"CREATE TABLE IF NOT EXISTS loadout (
            account_id INTEGER PRIMARY KEY,
            character TEXT NOT NULL,
            bundle TEXT NOT NULL,
            pet TEXT NOT NULL,
            weapon_skin TEXT NOT NULL,
            vehicle_skin TEXT NOT NULL,
            backpack TEXT NOT NULL,
            parachute TEXT NOT NULL,
            emote TEXT NOT NULL
        );");

        Execute(@"CREATE TABLE IF NOT EXISTS friends (
            account_id INTEGER NOT NULL,
            friend_name TEXT NOT NULL COLLATE NOCASE,
            created_at INTEGER NOT NULL DEFAULT 0,
            PRIMARY KEY (account_id, friend_name)
        );");

        Execute(@"CREATE TABLE IF NOT EXISTS history (
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            account_id INTEGER NOT NULL,
            mode TEXT NOT NULL,
            placement INTEGER NOT NULL,
            kills INTEGER NOT NULL,
            points INTEGER NOT NULL,
            at INTEGER NOT NULL
        );");

        Execute("CREATE INDEX IF NOT EXISTS idx_history_account ON history(account_id);");
    }

    private void Execute(string sql)
    {
        using var cmd = _db.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    private static byte[] Derive(string password, byte[] salt)
    {
        using var pbkdf2 = new Rfc2898DeriveBytes(password, salt, 120_000, HashAlgorithmName.SHA256);
        return pbkdf2.GetBytes(32);
    }

    private static byte[] NewSalt()
    {
        var salt = new byte[16];
        RandomNumberGenerator.Fill(salt);
        return salt;
    }

    private static bool ConstantTimeEquals(byte[] a, byte[] b)
    {
        if (a == null || b == null || a.Length != b.Length) return false;
        return CryptographicOperations.FixedTimeEquals(a, b);
    }

    public static string NormalizeName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return string.Empty;
        var sb = new StringBuilder(16);
        foreach (char c in name.Trim())
        {
            if (sb.Length >= 16) break;
            if (char.IsLetterOrDigit(c) || c == '_') sb.Append(c);
        }
        return sb.ToString();
    }

    public (ProfileDto Profile, string Error) Register(string name, string password)
    {
        name = NormalizeName(name);
        if (name.Length < 3) return (null, "Name needs at least 3 letters or digits.");
        if (password == null || password.Length < 4) return (null, "Password needs at least 4 characters.");

        lock (_lock)
        {
            using (var check = _db.CreateCommand())
            {
                check.CommandText = "SELECT COUNT(1) FROM accounts WHERE name = $n";
                check.Parameters.AddWithValue("$n", name);
                if (Convert.ToInt64(check.ExecuteScalar()) > 0) return (null, "That name is already taken.");
            }

            byte[] salt = NewSalt();
            byte[] hash = Derive(password, salt);
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

            long accountId;
            using (var insert = _db.CreateCommand())
            {
                insert.CommandText = @"INSERT INTO accounts (name, salt, hash, coins, diamonds, rank_points, matches, wins, kills, created_at)
                                       VALUES ($n, $s, $h, 800, 25, 0, 0, 0, 0, $t);
                                       SELECT last_insert_rowid();";
                insert.Parameters.AddWithValue("$n", name);
                insert.Parameters.AddWithValue("$s", salt);
                insert.Parameters.AddWithValue("$h", hash);
                insert.Parameters.AddWithValue("$t", now);
                accountId = Convert.ToInt64(insert.ExecuteScalar());
            }

            foreach (string item in Catalog.StarterIds()) GrantItemLocked(accountId, item);
            EnsureLoadoutLocked(accountId);
            return (LoadProfileLocked(accountId), null);
        }
    }

    public (ProfileDto Profile, string Error) Login(string name, string password)
    {
        name = NormalizeName(name);
        if (name.Length == 0) return (null, "Enter a name.");

        lock (_lock)
        {
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "SELECT id, salt, hash FROM accounts WHERE name = $n";
            cmd.Parameters.AddWithValue("$n", name);
            using var reader = cmd.ExecuteReader();
            if (!reader.Read()) return (null, "No account with that name. Create one first.");

            long id = reader.GetInt64(0);
            var salt = (byte[])reader["salt"];
            var hash = (byte[])reader["hash"];
            reader.Close();

            if (!ConstantTimeEquals(Derive(password ?? string.Empty, salt), hash))
                return (null, "Wrong password.");

            EnsureLoadoutLocked(id);
            return (LoadProfileLocked(id), null);
        }
    }

    public ProfileDto LoadProfile(long accountId)
    {
        lock (_lock) return LoadProfileLocked(accountId);
    }

    private ProfileDto LoadProfileLocked(long accountId)
    {
        var profile = new ProfileDto { AccountId = accountId };

        using (var cmd = _db.CreateCommand())
        {
            cmd.CommandText = "SELECT name, coins, diamonds, rank_points, matches, wins, kills FROM accounts WHERE id = $id";
            cmd.Parameters.AddWithValue("$id", accountId);
            using var reader = cmd.ExecuteReader();
            if (!reader.Read()) return null;
            profile.Name = reader.GetString(0);
            profile.Coins = reader.GetInt32(1);
            profile.Diamonds = reader.GetInt32(2);
            profile.RankPoints = reader.GetInt32(3);
            profile.Matches = reader.GetInt32(4);
            profile.Wins = reader.GetInt32(5);
            profile.Kills = reader.GetInt32(6);
            reader.Close();
        }

        using (var cmd = _db.CreateCommand())
        {
            cmd.CommandText = "SELECT item_id FROM inventory WHERE account_id = $id ORDER BY acquired_at";
            cmd.Parameters.AddWithValue("$id", accountId);
            using var reader = cmd.ExecuteReader();
            while (reader.Read()) profile.Owned.Add(reader.GetString(0));
            reader.Close();
        }

        profile.Loadout = LoadLoadoutLocked(accountId);
        profile.Friends = LoadFriendsLocked(accountId);
        profile.History = LoadHistoryLocked(accountId);

        var tier = Ranks.TierFor(profile.RankPoints);
        profile.RankName = tier.Name;
        profile.RankProgress = Ranks.Progress(profile.RankPoints);
        return profile;
    }

    public LoadoutDto LoadLoadout(long accountId)
    {
        lock (_lock) return LoadLoadoutLocked(accountId);
    }

    private LoadoutDto LoadLoadoutLocked(long accountId)
    {
        using var cmd = _db.CreateCommand();
        cmd.CommandText = @"SELECT character, bundle, pet, weapon_skin, vehicle_skin, backpack, parachute, emote
                            FROM loadout WHERE account_id = $id";
        cmd.Parameters.AddWithValue("$id", accountId);
        using var reader = cmd.ExecuteReader();
        if (!reader.Read())
        {
            reader.Close();
            EnsureLoadoutLocked(accountId);
            return LoadLoadoutLocked(accountId);
        }

        var l = new LoadoutDto
        {
            Character = reader.GetString(0),
            Bundle = reader.GetString(1),
            Pet = reader.GetString(2),
            WeaponSkin = reader.GetString(3),
            VehicleSkin = reader.GetString(4),
            Backpack = reader.GetString(5),
            Parachute = reader.GetString(6),
            Emote = reader.GetString(7),
        };
        return l;
    }

    private void EnsureLoadoutLocked(long accountId)
    {
        var owned = new HashSet<string>(StringComparer.Ordinal);
        using (var cmd = _db.CreateCommand())
        {
            cmd.CommandText = "SELECT item_id FROM inventory WHERE account_id = $id";
            cmd.Parameters.AddWithValue("$id", accountId);
            using var reader = cmd.ExecuteReader();
            while (reader.Read()) owned.Add(reader.GetString(0));
        }

        string character = Catalog.Characters.FirstOrDefault(c => owned.Contains(c.Id))?.Id ?? "char_kade";
        string bundle = Catalog.Bundles.FirstOrDefault(c => owned.Contains(c.Id))?.Id ?? "bundle_recruit";
        string pet = Catalog.Pets.FirstOrDefault(c => owned.Contains(c.Id))?.Id ?? string.Empty;
        string backpack = Catalog.Backpacks.FirstOrDefault(c => owned.Contains(c.Id))?.Id ?? string.Empty;
        string parachute = Catalog.Parachutes.FirstOrDefault(c => owned.Contains(c.Id))?.Id ?? string.Empty;
        string emote = Catalog.Emotes.FirstOrDefault(c => owned.Contains(c.Id))?.Id ?? string.Empty;

        using var insert = _db.CreateCommand();
        insert.CommandText = @"INSERT INTO loadout (account_id, character, bundle, pet, weapon_skin, vehicle_skin, backpack, parachute, emote)
                               VALUES ($id, $c, $b, $p, '', '', $bp, $pc, $e)
                               ON CONFLICT(account_id) DO NOTHING";
        insert.Parameters.AddWithValue("$id", accountId);
        insert.Parameters.AddWithValue("$c", character);
        insert.Parameters.AddWithValue("$b", bundle);
        insert.Parameters.AddWithValue("$p", pet);
        insert.Parameters.AddWithValue("$bp", backpack);
        insert.Parameters.AddWithValue("$pc", parachute);
        insert.Parameters.AddWithValue("$e", emote);
        insert.ExecuteNonQuery();
    }

    public (bool Ok, string Error) SaveLoadout(long accountId, LoadoutDto loadout)
    {
        if (loadout == null) return (false, "Missing loadout.");

        lock (_lock)
        {
            var owned = new HashSet<string>(StringComparer.Ordinal);
            using (var cmd = _db.CreateCommand())
            {
                cmd.CommandText = "SELECT item_id FROM inventory WHERE account_id = $id";
                cmd.Parameters.AddWithValue("$id", accountId);
                using var reader = cmd.ExecuteReader();
                while (reader.Read()) owned.Add(reader.GetString(0));
            }

            string Pick(string requested, string category, string fallback)
            {
                if (!string.IsNullOrEmpty(requested) && owned.Contains(requested) &&
                    Catalog.CategoryOf(requested) == category) return requested;
                return fallback;
            }

            string character = Pick(loadout.Character, "character", "char_kade");
            string bundle = Pick(loadout.Bundle, "bundle", "bundle_recruit");
            string pet = Pick(loadout.Pet, "pet", string.Empty);
            string backpack = Pick(loadout.Backpack, "backpack", string.Empty);
            string parachute = Pick(loadout.Parachute, "parachute", string.Empty);
            string emote = Pick(loadout.Emote, "emote", string.Empty);

            string weaponSkin = loadout.WeaponSkin ?? string.Empty;
            if (weaponSkin.Length > 0 && (!owned.Contains(weaponSkin) || Catalog.WeaponSkin(weaponSkin) == null))
                weaponSkin = string.Empty;

            string vehicleSkin = loadout.VehicleSkin ?? string.Empty;
            if (vehicleSkin.Length > 0 && (!owned.Contains(vehicleSkin) || Catalog.VehicleSkin(vehicleSkin) == null))
                vehicleSkin = string.Empty;

            using var cmd2 = _db.CreateCommand();
            cmd2.CommandText = @"UPDATE loadout SET character=$c, bundle=$b, pet=$p, weapon_skin=$ws,
                                 vehicle_skin=$vs, backpack=$bp, parachute=$pc, emote=$e WHERE account_id=$id";
            cmd2.Parameters.AddWithValue("$c", character);
            cmd2.Parameters.AddWithValue("$b", bundle);
            cmd2.Parameters.AddWithValue("$p", pet);
            cmd2.Parameters.AddWithValue("$ws", weaponSkin);
            cmd2.Parameters.AddWithValue("$vs", vehicleSkin);
            cmd2.Parameters.AddWithValue("$bp", backpack);
            cmd2.Parameters.AddWithValue("$pc", parachute);
            cmd2.Parameters.AddWithValue("$e", emote);
            cmd2.Parameters.AddWithValue("$id", accountId);
            cmd2.ExecuteNonQuery();
            return (true, null);
        }
    }

    private void GrantItemLocked(long accountId, string itemId)
    {
        using var cmd = _db.CreateCommand();
        cmd.CommandText = @"INSERT OR IGNORE INTO inventory (account_id, item_id, acquired_at)
                            VALUES ($id, $item, $t)";
        cmd.Parameters.AddWithValue("$id", accountId);
        cmd.Parameters.AddWithValue("$item", itemId);
        cmd.Parameters.AddWithValue("$t", DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        cmd.ExecuteNonQuery();
    }

    public (bool Ok, string Error, ProfileDto Profile) Buy(long accountId, string itemId)
    {
        var price = Catalog.PriceOf(itemId);
        if (price == null) return (false, "That item is not for sale.", null);

        lock (_lock)
        {
            using (var check = _db.CreateCommand())
            {
                check.CommandText = "SELECT COUNT(1) FROM inventory WHERE account_id=$id AND item_id=$item";
                check.Parameters.AddWithValue("$id", accountId);
                check.Parameters.AddWithValue("$item", itemId);
                if (Convert.ToInt64(check.ExecuteScalar()) > 0) return (false, "You already own that item.", null);
            }

            using (var wallet = _db.CreateCommand())
            {
                wallet.CommandText = "SELECT coins, diamonds FROM accounts WHERE id=$id";
                wallet.Parameters.AddWithValue("$id", accountId);
                using var reader = wallet.ExecuteReader();
                if (!reader.Read()) return (false, "Account not found.", null);
                int coins = reader.GetInt32(0);
                int diamonds = reader.GetInt32(1);
                reader.Close();

                bool useDiamonds = price.Value.Currency == "diamonds";
                int balance = useDiamonds ? diamonds : coins;
                if (balance < price.Value.Price)
                    return (false, useDiamonds ? "Not enough diamonds." : "Not enough coins.", null);

                using var pay = _db.CreateCommand();
                pay.CommandText = useDiamonds
                    ? "UPDATE accounts SET diamonds = diamonds - $p WHERE id=$id"
                    : "UPDATE accounts SET coins = coins - $p WHERE id=$id";
                pay.Parameters.AddWithValue("$p", price.Value.Price);
                pay.Parameters.AddWithValue("$id", accountId);
                pay.ExecuteNonQuery();
            }

            GrantItemLocked(accountId, itemId);
            return (true, null, LoadProfileLocked(accountId));
        }
    }

    public (bool Ok, string Error, ProfileDto Profile, string RewardId) OpenLootBox(long accountId, string boxId)
    {
        var box = Catalog.LootBox(boxId);
        if (box == null) return (false, "Unknown crate.", null, null);

        lock (_lock)
        {
            using var wallet = _db.CreateCommand();
            wallet.CommandText = "SELECT coins, diamonds FROM accounts WHERE id=$id";
            wallet.Parameters.AddWithValue("$id", accountId);
            using var reader = wallet.ExecuteReader();
            if (!reader.Read()) return (false, "Account not found.", null, null);
            int coins = reader.GetInt32(0);
            int diamonds = reader.GetInt32(1);
            reader.Close();

            bool useDiamonds = box.Currency == "diamonds";
            if ((useDiamonds ? diamonds : coins) < box.Price)
                return (false, useDiamonds ? "Not enough diamonds." : "Not enough coins.", null, null);

            using (var pay = _db.CreateCommand())
            {
                pay.CommandText = useDiamonds
                    ? "UPDATE accounts SET diamonds = diamonds - $p WHERE id=$id"
                    : "UPDATE accounts SET coins = coins - $p WHERE id=$id";
                pay.Parameters.AddWithValue("$p", box.Price);
                pay.Parameters.AddWithValue("$id", accountId);
                pay.ExecuteNonQuery();
            }

            var owned = new HashSet<string>(StringComparer.Ordinal);
            using (var cmd = _db.CreateCommand())
            {
                cmd.CommandText = "SELECT item_id FROM inventory WHERE account_id=$id";
                cmd.Parameters.AddWithValue("$id", accountId);
                using var reader2 = cmd.ExecuteReader();
                while (reader2.Read()) owned.Add(reader2.GetString(0));
            }

            // Prefer an item the player does not own yet so crates always feel rewarding.
            var rng = new Rng(unchecked((int)DateTime.UtcNow.Ticks) ^ accountId.GetHashCode());
            var pool = box.Pool.Where(p => !owned.Contains(p)).ToList();
            if (pool.Count == 0) pool = box.Pool.ToList();
            string reward = pool[rng.Range(0, pool.Count)];

            GrantItemLocked(accountId, reward);
            return (true, null, LoadProfileLocked(accountId), reward);
        }
    }

    public void RecordMatch(long accountId, MatchResultDto result)
    {
        lock (_lock)
        {
            using var cmd = _db.CreateCommand();
            cmd.CommandText = @"UPDATE accounts SET rank_points = MAX(0, rank_points + $d),
                                matches = matches + 1,
                                wins = wins + $w,
                                kills = kills + $k,
                                coins = coins + $c
                                WHERE id = $id";
            cmd.Parameters.AddWithValue("$d", result.PointsDelta);
            cmd.Parameters.AddWithValue("$w", result.Victory ? 1 : 0);
            cmd.Parameters.AddWithValue("$k", result.Kills);
            cmd.Parameters.AddWithValue("$c", result.CoinsEarned);
            cmd.Parameters.AddWithValue("$id", accountId);
            cmd.ExecuteNonQuery();

            using var hist = _db.CreateCommand();
            hist.CommandText = @"INSERT INTO history (account_id, mode, placement, kills, points, at)
                                 VALUES ($id, $m, $p, $k, $pts, $t)";
            hist.Parameters.AddWithValue("$id", accountId);
            hist.Parameters.AddWithValue("$m", result.Mode);
            hist.Parameters.AddWithValue("$p", result.Placement);
            hist.Parameters.AddWithValue("$k", result.Kills);
            hist.Parameters.AddWithValue("$pts", result.PointsDelta);
            hist.Parameters.AddWithValue("$t", DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            hist.ExecuteNonQuery();
        }
    }

    public (bool Ok, string Error, List<FriendDto> Friends) AddFriend(long accountId, string friendName)
    {
        friendName = NormalizeName(friendName);
        if (friendName.Length < 3) return (false, "Enter a valid player name.", null);

        lock (_lock)
        {
            using (var exists = _db.CreateCommand())
            {
                exists.CommandText = "SELECT COUNT(1) FROM accounts WHERE name=$n";
                exists.Parameters.AddWithValue("$n", friendName);
                if (Convert.ToInt64(exists.ExecuteScalar()) == 0)
                    return (false, "No player with that name.", null);
            }

            using var cmd = _db.CreateCommand();
            cmd.CommandText = @"INSERT OR IGNORE INTO friends (account_id, friend_name, created_at)
                                VALUES ($id, $n, $t)";
            cmd.Parameters.AddWithValue("$id", accountId);
            cmd.Parameters.AddWithValue("$n", friendName);
            cmd.Parameters.AddWithValue("$t", DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            cmd.ExecuteNonQuery();
            return (true, null, LoadFriendsLocked(accountId));
        }
    }

    private List<FriendDto> LoadFriendsLocked(long accountId)
    {
        var list = new List<FriendDto>();
        using var cmd = _db.CreateCommand();
        cmd.CommandText = @"SELECT f.friend_name, a.rank_points FROM friends f
                            LEFT JOIN accounts a ON a.name = f.friend_name
                            WHERE f.account_id = $id ORDER BY f.friend_name";
        cmd.Parameters.AddWithValue("$id", accountId);
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new FriendDto
            {
                Name = reader.GetString(0),
                RankPoints = reader.IsDBNull(1) ? 0 : reader.GetInt32(1),
                Online = false,
                Status = "Offline",
            });
        }
        return list;
    }

    private List<MatchHistoryDto> LoadHistoryLocked(long accountId)
    {
        var list = new List<MatchHistoryDto>();
        using var cmd = _db.CreateCommand();
        cmd.CommandText = @"SELECT mode, placement, kills, points, at FROM history
                            WHERE account_id=$id ORDER BY at DESC LIMIT 10";
        cmd.Parameters.AddWithValue("$id", accountId);
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new MatchHistoryDto
            {
                Mode = reader.GetString(0),
                Placement = reader.GetInt32(1),
                Kills = reader.GetInt32(2),
                Points = reader.GetInt32(3),
                AtUnix = reader.GetInt64(4),
            });
        }
        return list;
    }

    public int TotalAccounts()
    {
        lock (_lock)
        {
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "SELECT COUNT(1) FROM accounts";
            return Convert.ToInt32(cmd.ExecuteScalar());
        }
    }

    public void Dispose()
    {
        lock (_lock) _db.Dispose();
    }
}
