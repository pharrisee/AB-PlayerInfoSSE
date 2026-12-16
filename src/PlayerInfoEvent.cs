using System;
using System.IO;
using UnityEngine;
using Utf8Json;
using Webserver.SSE;
using Webserver.UrlHandlers;

namespace PlayerInfoSSE
{
    /// <summary>
    /// Example SSE channel. SseHandler finds this concrete AbsEvent subclass by
    /// reflection and constructs it with (SseHandler), then calls AddEvent with
    /// Name ("playerinfo") and creates the webevent.playerinfo permission module.
    ///
    /// Subscribe: GET /sse/?events=playerinfo
    /// Event:      event: playerInfo
    ///             data: one JSON player object per line
    /// </summary>
    public class PlayerInfoEvent : AbsEvent
    {
        private long nextSendTicks;
        private bool stopped;
        private bool subscribedSpawn;
        private bool subscribedUpdate;

        public PlayerInfoEvent(SseHandler _parent)
            : base(_parent, _reuseEncodingBuffer: true, _name: "playerinfo")
        {
            PlayerInfoMod.Add(this);
            ApplySettings();
        }

        internal void ApplySettings()
        {
            if (stopped)
            {
                return;
            }
            if (!Settings.Enabled)
            {
                Unsubscribe();
                return;
            }
            if (Settings.SendOnSpawn)
            {
                if (!subscribedSpawn)
                {
                    ModEvents.PlayerSpawnedInWorld.RegisterHandler(OnPlayerSpawned);
                    subscribedSpawn = true;
                }
            }
            else if (subscribedSpawn)
            {
                ModEvents.PlayerSpawnedInWorld.UnregisterHandler(OnPlayerSpawned);
                subscribedSpawn = false;
            }
            if (Settings.IntervalSeconds > 0)
            {
                if (!subscribedUpdate)
                {
                    ModEvents.GameUpdate.RegisterHandler(OnGameUpdate);
                    subscribedUpdate = true;
                }
                nextSendTicks = DateTime.UtcNow.Ticks;
            }
            else if (subscribedUpdate)
            {
                ModEvents.GameUpdate.UnregisterHandler(OnGameUpdate);
                subscribedUpdate = false;
            }
        }

        internal void Stop()
        {
            if (stopped)
            {
                return;
            }
            stopped = true;
            Unsubscribe();
        }

        private void Unsubscribe()
        {
            if (subscribedSpawn)
            {
                ModEvents.PlayerSpawnedInWorld.UnregisterHandler(OnPlayerSpawned);
                subscribedSpawn = false;
            }
            if (subscribedUpdate)
            {
                ModEvents.GameUpdate.UnregisterHandler(OnGameUpdate);
                subscribedUpdate = false;
            }
        }

        private void OnPlayerSpawned(ref ModEvents.SPlayerSpawnedInWorldData _data)
        {
            try
            {
                World world = GameManager.Instance != null ? GameManager.Instance.World : null;
                Entity entity = world != null ? world.GetEntity(_data.EntityId) : null;
                if (!(entity is EntityPlayer player))
                {
                    return;
                }
                SendPlayer(player, "spawn", _data.RespawnType.ToString());
            }
            catch (Exception e)
            {
                Log.Warning("[PlayerInfoSSE] playerInfo: " + e.Message);
            }
        }

        private void OnGameUpdate(ref ModEvents.SGameUpdateData _data)
        {
            long now = DateTime.UtcNow.Ticks;
            if (now < nextSendTicks)
            {
                return;
            }
            nextSendTicks = now + (long)Settings.IntervalSeconds * TimeSpan.TicksPerSecond;

            try
            {
                World world = GameManager.Instance != null ? GameManager.Instance.World : null;
                if (world == null || world.Players == null)
                {
                    return;
                }
                foreach (EntityPlayer player in world.Players.list)
                {
                    if (player == null)
                    {
                        continue;
                    }
                    try
                    {
                        SendPlayer(player, "interval", null);
                    }
                    catch (Exception e)
                    {
                        Log.Warning("[PlayerInfoSSE] playerInfo " + player.entityId + ": " + e.Message);
                    }
                }
            }
            catch (Exception e)
            {
                Log.Warning("[PlayerInfoSSE] playerInfo: " + e.Message);
            }
        }

        private void SendPlayer(EntityPlayer _player, string _trigger, string _respawnReason)
        {
            World world = GameManager.Instance != null ? GameManager.Instance.World : null;
            ClientInfo client = GetClient(_player.entityId);

            JsonWriter writer = default;
            writer.WriteBeginObject();
            bool first = true;

            Property(ref writer, ref first, "timestamp");
            writer.WriteString(DateTime.UtcNow.ToString("O"));
            Property(ref writer, ref first, "trigger");
            writer.WriteString(_trigger);
            if (!string.IsNullOrEmpty(_respawnReason))
            {
                Property(ref writer, ref first, "respawnReason");
                writer.WriteString(_respawnReason);
            }

            Property(ref writer, ref first, "entityId");
            writer.WriteInt32(_player.entityId);
            Property(ref writer, ref first, "name");
            writer.WriteString(PlayerName(_player));
            Property(ref writer, ref first, "platformId");
            WriteNullableString(ref writer, PlatformId(_player, client));

            Property(ref writer, ref first, "client");
            WriteClient(ref writer, client);

            Property(ref writer, ref first, "admin");
            writer.WriteBoolean(_player.IsAdmin);
            Property(ref writer, ref first, "spectator");
            writer.WriteBoolean(_player.IsSpectator);
            Property(ref writer, ref first, "dead");
            writer.WriteBoolean(_player.IsDead());
            Property(ref writer, ref first, "godMode");
            writer.WriteBoolean(_player.IsGodMode != null && _player.IsGodMode.Value);
            Property(ref writer, ref first, "crouching");
            writer.WriteBoolean(_player.IsCrouching);
            Property(ref writer, ref first, "inTrader");
            writer.WriteBoolean(_player.IsInTrader);
            Property(ref writer, ref first, "teamNumber");
            writer.WriteInt32(_player.TeamNumber);

            Property(ref writer, ref first, "position");
            WriteVector3(ref writer, _player.GetPosition());
            Property(ref writer, ref first, "blockPosition");
            WriteVector3i(ref writer, _player.GetBlockPosition());
            Property(ref writer, ref first, "rotation");
            WriteVector3(ref writer, _player.rotation);
            Property(ref writer, ref first, "biome");
            WriteBiome(ref writer, _player);
            Property(ref writer, ref first, "prefab");
            WriteNullableString(ref writer, PrefabName(_player));
            Property(ref writer, ref first, "day");
            writer.WriteInt32(world != null ? GameUtils.WorldTimeToDays(world.worldTime) : 0);
            Property(ref writer, ref first, "worldTime");
            writer.WriteUInt64(world != null ? world.worldTime : 0UL);

            Property(ref writer, ref first, "stats");
            WriteStats(ref writer, _player, client);
            Property(ref writer, ref first, "buffs");
            WriteBuffs(ref writer, _player);
            Property(ref writer, ref first, "inventory");
            WriteInventory(ref writer, _player, client);
            Property(ref writer, ref first, "party");
            WriteParty(ref writer, _player);
            Property(ref writer, ref first, "attachedTo");
            WriteAttachedTo(ref writer, _player);
            Property(ref writer, ref first, "activeQuest");
            WriteActiveQuest(ref writer, _player);

            writer.WriteEndObject();
            SendData("playerInfo", writer.ToString());
        }

        private static void WriteClient(ref JsonWriter _writer, ClientInfo _client)
        {
            if (_client == null)
            {
                _writer.WriteNull();
                return;
            }
            bool first = true;
            _writer.WriteBeginObject();
            Property(ref _writer, ref first, "platformId");
            WriteNullableString(ref _writer, _client.PlatformId != null ? _client.PlatformId.CombinedString : null);
            Property(ref _writer, ref first, "crossPlatformId");
            WriteNullableString(ref _writer, _client.CrossplatformId != null ? _client.CrossplatformId.CombinedString : null);
            Property(ref _writer, ref first, "ping");
            _writer.WriteInt32(_client.ping);
            Property(ref _writer, ref first, "ip");
            string ip = null;
            try
            {
                if (_client.network != null)
                {
                    ip = _client.ip;
                }
            }
            catch
            {
                ip = null;
            }
            WriteNullableString(ref _writer, ip);
            _writer.WriteEndObject();
        }

        private static void WriteStats(ref JsonWriter _writer, EntityPlayer _player, ClientInfo _client)
        {
            PlayerEntityStats stats = _player.PlayerStats;
            Progression progression = _player.Progression;

            bool first = true;
            _writer.WriteBeginObject();
            Property(ref _writer, ref first, "health");
            WriteStat(ref _writer, stats != null ? stats.Health : null);
            Property(ref _writer, ref first, "stamina");
            WriteStat(ref _writer, stats != null ? stats.Stamina : null);
            Property(ref _writer, ref first, "food");
            WriteStat(ref _writer, stats != null ? stats.Food : null);
            Property(ref _writer, ref first, "water");
            WriteStat(ref _writer, stats != null ? stats.Water : null);

            Property(ref _writer, ref first, "level");
            _writer.WriteInt32(progression != null ? progression.Level : 0);
            Property(ref _writer, ref first, "xpNeededForNextLevel");
            _writer.WriteInt32(progression != null ? progression.GetExpForNextLevel() : 0);
            Property(ref _writer, ref first, "xpRemaining");
            _writer.WriteInt32(progression != null ? progression.ExpToNextLevel : 0);
            Property(ref _writer, ref first, "levelProgress");
            _writer.WriteSingle(progression != null ? progression.GetLevelProgressPercentage() : 0f);
            Property(ref _writer, ref first, "skillPoints");
            _writer.WriteInt32(ReadClientSkillPoints(_client, progression != null ? progression.SkillPoints : 0));
            Property(ref _writer, ref first, "gameStage");
            _writer.WriteInt32(_player.gameStage);

            Property(ref _writer, ref first, "killedZombies");
            _writer.WriteInt32(_player.KilledZombies);
            Property(ref _writer, ref first, "killedPlayers");
            _writer.WriteInt32(_player.KilledPlayers);
            Property(ref _writer, ref first, "deaths");
            _writer.WriteInt32(_player.Died);
            Property(ref _writer, ref first, "score");
            _writer.WriteInt32(_client != null && _client.latestPlayerData != null ? _client.latestPlayerData.score : _player.Score);
            Property(ref _writer, ref first, "totalItemsCrafted");
            _writer.WriteUInt32(_player.totalItemsCrafted);
            Property(ref _writer, ref first, "playTimeSeconds");
            _writer.WriteSingle(_player.totalTimePlayed * 60f);
            Property(ref _writer, ref first, "currentLifeSeconds");
            _writer.WriteSingle(_player.currentLife * 60f);
            Property(ref _writer, ref first, "longestLifeSeconds");
            _writer.WriteSingle(_player.longestLife * 60f);
            _writer.WriteEndObject();
        }

        private static int ReadClientSkillPoints(ClientInfo _client, int _fallback)
        {
            if (_client == null || _client.latestPlayerData == null)
            {
                return _fallback;
            }
            MemoryStream blob = _client.latestPlayerData.progressionData;
            if (blob == null || blob.Length < 9)
            {
                return _fallback;
            }
            try
            {
                int skillPoints = _fallback;
                StreamUtils.FromBlob(blob, _reader =>
                {
                    if (_reader.ReadByte() != 3)
                    {
                        return;
                    }
                    _reader.ReadUInt16();
                    _reader.ReadInt32();
                    skillPoints = _reader.ReadUInt16();
                });
                return skillPoints;
            }
            catch (Exception e)
            {
                Log.Warning("[PlayerInfoSSE] playerInfo progression snapshot: " + e.Message);
                return _fallback;
            }
        }

        private static void WriteStat(ref JsonWriter _writer, Stat _stat)
        {
            if (_stat == null)
            {
                _writer.WriteNull();
                return;
            }
            bool first = true;
            _writer.WriteBeginObject();
            Property(ref _writer, ref first, "value");
            _writer.WriteSingle(_stat.Value);
            Property(ref _writer, ref first, "max");
            _writer.WriteSingle(_stat.Max);
            Property(ref _writer, ref first, "modifiedMax");
            _writer.WriteSingle(_stat.ModifiedMax);
            Property(ref _writer, ref first, "percent");
            _writer.WriteSingle(_stat.ValuePercent);
            _writer.WriteEndObject();
        }

        private static void WriteBuffs(ref JsonWriter _writer, EntityPlayer _player)
        {
            bool firstBuff = true;
            _writer.WriteBeginArray();
            if (_player.Buffs != null && _player.Buffs.ActiveBuffs != null)
            {
                foreach (BuffValue buff in _player.Buffs.ActiveBuffs)
                {
                    if (buff == null || string.IsNullOrEmpty(buff.BuffName))
                    {
                        continue;
                    }
                    if (!firstBuff)
                    {
                        _writer.WriteValueSeparator();
                    }
                    firstBuff = false;
                    bool first = true;
                    _writer.WriteBeginObject();
                    Property(ref _writer, ref first, "name");
                    _writer.WriteString(buff.BuffName);
                    Property(ref _writer, ref first, "durationSeconds");
                    _writer.WriteSingle(buff.DurationInSeconds);
                    Property(ref _writer, ref first, "stackEffectMultiplier");
                    _writer.WriteInt32(buff.StackEffectMultiplier);
                    Property(ref _writer, ref first, "paused");
                    _writer.WriteBoolean(buff.Paused);
                    _writer.WriteEndObject();
                }
            }
            _writer.WriteEndArray();
        }

        private static void WriteInventory(ref JsonWriter _writer, EntityPlayer _player, ClientInfo _client)
        {
            Inventory liveInventory = _player.inventory;
            Equipment equipment = _player.equipment;

            Bag bag = ReadClientBag(_client) ?? _player.bag;
            ItemStackGrid beltGrid = null;
            int beltSize = 0;
            int selectedSlot = -1;
            if (!TryReadClientToolbelt(_client, out beltGrid, out int snapshotSelected))
            {
                beltGrid = liveInventory != null ? liveInventory.ItemGrid : null;
                beltSize = liveInventory != null ? liveInventory.Length : 0;
                selectedSlot = liveInventory != null ? liveInventory.holdingItemIdx : -1;
            }
            else
            {
                beltSize = beltGrid.Length;
                selectedSlot = liveInventory != null ? liveInventory.holdingItemIdx : snapshotSelected;
                if (selectedSlot < 0 || selectedSlot >= beltSize)
                {
                    selectedSlot = snapshotSelected;
                }
            }

            bool first = true;
            _writer.WriteBeginObject();

            Property(ref _writer, ref first, "backpack");
            bool firstBackpack = true;
            _writer.WriteBeginObject();
            Property(ref _writer, ref firstBackpack, "capacity");
            _writer.WriteInt32(bag != null ? bag.SlotCount : 0);
            Property(ref _writer, ref firstBackpack, "usedSlots");
            _writer.WriteInt32(bag != null ? bag.GetUsedSlotCount() : 0);
            Property(ref _writer, ref firstBackpack, "items");
            WriteItems(ref _writer, bag != null ? bag.ItemGrid : null);
            _writer.WriteEndObject();

            Property(ref _writer, ref first, "belt");
            bool firstBelt = true;
            _writer.WriteBeginObject();
            Property(ref _writer, ref firstBelt, "size");
            _writer.WriteInt32(beltSize);
            Property(ref _writer, ref firstBelt, "selectedSlot");
            _writer.WriteInt32(selectedSlot);
            Property(ref _writer, ref firstBelt, "items");
            WriteItems(ref _writer, beltGrid);
            _writer.WriteEndObject();

            Property(ref _writer, ref first, "equipment");
            bool firstEquipment = true;
            _writer.WriteBeginObject();
            Property(ref _writer, ref firstEquipment, "size");
            _writer.WriteInt32(equipment != null ? equipment.GetSlotCount() : 0);
            Property(ref _writer, ref firstEquipment, "items");
            WriteItems(ref _writer, equipment != null ? equipment.ItemGrid : null);
            _writer.WriteEndObject();

            Property(ref _writer, ref first, "held");
            WriteHeld(ref _writer, _player);

            _writer.WriteEndObject();
        }

        private static Bag ReadClientBag(ClientInfo _client)
        {
            if (_client == null || _client.latestPlayerData == null)
            {
                return null;
            }
            MemoryStream blob = _client.latestPlayerData.bagData;
            if (blob == null || blob.Length == 0)
            {
                return null;
            }
            try
            {
                Bag bag = null;
                StreamUtils.FromBlob(blob, _reader =>
                {
                    bag = Bag.Read(_reader, XUiC_ItemStack.StackLocationTypes.Backpack, StreamModeRead.Persistency, null);
                });
                return bag;
            }
            catch (Exception e)
            {
                Log.Warning("[PlayerInfoSSE] playerInfo bag snapshot: " + e.Message);
                return null;
            }
        }

        private static bool TryReadClientToolbelt(ClientInfo _client, out ItemStackGrid _grid, out int _selectedSlot)
        {
            _grid = null;
            _selectedSlot = -1;
            if (_client == null || _client.latestPlayerData == null)
            {
                return false;
            }
            MemoryStream blob = _client.latestPlayerData.inventoryData;
            if (blob == null || blob.Length == 0)
            {
                return false;
            }
            try
            {
                ItemStackGrid grid = null;
                int selected = -1;
                StreamUtils.FromBlob(blob, _reader =>
                {
                    _reader.ReadByte();
                    grid = ItemStackGrid.Read(_reader, StreamModeRead.Persistency);
                    selected = _reader.ReadByte();
                });
                if (grid == null)
                {
                    return false;
                }
                _grid = grid;
                _selectedSlot = selected;
                return true;
            }
            catch (Exception e)
            {
                Log.Warning("[PlayerInfoSSE] playerInfo toolbelt snapshot: " + e.Message);
                return false;
            }
        }

        private static void WriteHeld(ref JsonWriter _writer, EntityPlayer _player)
        {
            Inventory inventory = _player.inventory;
            Hand hand = _player.Hand;
            ItemStack stack = inventory != null && hand != null ? inventory.holdingItemStack : null;
            bool usingBareHand = hand != null && hand.UsingBareHand();

            bool first = true;
            _writer.WriteBeginObject();
            Property(ref _writer, ref first, "slot");
            _writer.WriteInt32(inventory != null ? inventory.holdingItemIdx : -1);
            Property(ref _writer, ref first, "usingBareHand");
            _writer.WriteBoolean(usingBareHand);
            Property(ref _writer, ref first, "item");
            if (usingBareHand || stack == null || stack.IsEmpty())
            {
                _writer.WriteNull();
            }
            else
            {
                bool firstItem = true;
                _writer.WriteBeginObject();
                WriteItemFields(ref _writer, ref firstItem, stack);
                _writer.WriteEndObject();
            }
            _writer.WriteEndObject();
        }

        private static void WriteItems(ref JsonWriter _writer, ItemStackGrid _grid)
        {
            bool firstItem = true;
            _writer.WriteBeginArray();
            if (_grid != null)
            {
                for (int i = 0; i < _grid.Length; i++)
                {
                    ItemStack stack = _grid[i];
                    if (stack == null || stack.IsEmpty())
                    {
                        continue;
                    }
                    if (!firstItem)
                    {
                        _writer.WriteValueSeparator();
                    }
                    firstItem = false;
                    bool first = true;
                    _writer.WriteBeginObject();
                    Property(ref _writer, ref first, "slot");
                    _writer.WriteInt32(i);
                    WriteItemFields(ref _writer, ref first, stack);
                    _writer.WriteEndObject();
                }
            }
            _writer.WriteEndArray();
        }

        private static void WriteItemFields(ref JsonWriter _writer, ref bool _first, ItemStack _stack)
        {
            ItemValue value = _stack.itemValue;
            ItemClass itemClass = value != null ? value.ItemClass : null;
            string itemId = itemClass != null && itemClass.Name != null ? itemClass.Name : string.Empty;
            string displayName = itemClass != null ? itemClass.GetLocalizedItemName() : null;
            if (string.IsNullOrEmpty(displayName))
            {
                displayName = itemId;
            }

            Property(ref _writer, ref _first, "item");
            _writer.WriteString(itemId);
            Property(ref _writer, ref _first, "name");
            _writer.WriteString(displayName);
            Property(ref _writer, ref _first, "count");
            _writer.WriteInt32(_stack.count);
            Property(ref _writer, ref _first, "quality");
            _writer.WriteInt32(value != null ? value.Quality : 0);

            int maxDurability = 0;
            float durability = 0f;
            float percentUsesLeft = 1f;
            if (value != null && itemClass != null)
            {
                maxDurability = value.MaxUseTimes;
                if (maxDurability > 0)
                {
                    durability = maxDurability - value.UseTimes;
                    percentUsesLeft = value.PercentUsesLeft;
                }
            }
            Property(ref _writer, ref _first, "durability");
            _writer.WriteSingle(durability);
            Property(ref _writer, ref _first, "maxDurability");
            _writer.WriteInt32(maxDurability);
            Property(ref _writer, ref _first, "percentUsesLeft");
            _writer.WriteSingle(percentUsesLeft);

            Property(ref _writer, ref _first, "mods");
            bool firstMod = true;
            _writer.WriteBeginArray();
            if (value != null && itemClass != null)
            {
                int count = value.ModificationCount;
                for (int i = 0; i < count; i++)
                {
                    ItemValue mod = value.GetModification(i);
                    ItemClass modClass = mod != null ? mod.ItemClass : null;
                    if (modClass == null)
                    {
                        continue;
                    }
                    if (!firstMod)
                    {
                        _writer.WriteValueSeparator();
                    }
                    firstMod = false;
                    _writer.WriteString(modClass.Name ?? string.Empty);
                }
            }
            _writer.WriteEndArray();
        }

        private static void WriteBiome(ref JsonWriter _writer, EntityPlayer _player)
        {
            BiomeDefinition biome = _player.biomeStandingOn;
            if (biome == null && _player.world != null)
            {
                Vector3i blockPos = _player.GetBlockPosition();
                biome = _player.world.GetBiome(blockPos.x, blockPos.z);
            }
            if (biome == null)
            {
                _writer.WriteNull();
                return;
            }
            bool first = true;
            _writer.WriteBeginObject();
            Property(ref _writer, ref first, "id");
            _writer.WriteInt32(biome.m_Id);
            Property(ref _writer, ref first, "name");
            _writer.WriteString(biome.m_sBiomeName ?? string.Empty);
            Property(ref _writer, ref first, "localizedName");
            _writer.WriteString(biome.LocalizedName ?? string.Empty);
            _writer.WriteEndObject();
        }

        private static void WriteParty(ref JsonWriter _writer, EntityPlayer _player)
        {
            Party party = _player.Party;
            if (party == null)
            {
                _writer.WriteNull();
                return;
            }
            bool first = true;
            _writer.WriteBeginObject();
            Property(ref _writer, ref first, "id");
            _writer.WriteInt32(party.PartyID);
            Property(ref _writer, ref first, "leader");
            WriteNullableString(ref _writer, party.Leader != null ? PlayerName(party.Leader) : null);
            Property(ref _writer, ref first, "members");
            bool firstMember = true;
            _writer.WriteBeginArray();
            if (party.MemberList != null)
            {
                for (int i = 0; i < party.MemberList.Count; i++)
                {
                    EntityPlayer member = party.MemberList[i];
                    if (member == null)
                    {
                        continue;
                    }
                    if (!firstMember)
                    {
                        _writer.WriteValueSeparator();
                    }
                    firstMember = false;
                    bool firstMemberObject = true;
                    _writer.WriteBeginObject();
                    Property(ref _writer, ref firstMemberObject, "entityId");
                    _writer.WriteInt32(member.entityId);
                    Property(ref _writer, ref firstMemberObject, "name");
                    _writer.WriteString(PlayerName(member));
                    _writer.WriteEndObject();
                }
            }
            _writer.WriteEndArray();
            _writer.WriteEndObject();
        }

        private static void WriteAttachedTo(ref JsonWriter _writer, EntityPlayer _player)
        {
            Entity attached = _player.AttachedToEntity;
            if (attached == null)
            {
                _writer.WriteNull();
                return;
            }
            bool first = true;
            _writer.WriteBeginObject();
            Property(ref _writer, ref first, "entityId");
            _writer.WriteInt32(attached.entityId);
            Property(ref _writer, ref first, "name");
            _writer.WriteString(EntityName(attached));
            _writer.WriteEndObject();
        }

        private static void WriteActiveQuest(ref JsonWriter _writer, EntityPlayer _player)
        {
            QuestJournal journal = _player.QuestJournal;
            Quest quest = journal != null ? (journal.ActiveQuest ?? journal.FindActiveQuest()) : null;
            if (quest == null)
            {
                _writer.WriteNull();
                return;
            }
            QuestClass questClass = quest.QuestClass;
            bool first = true;
            _writer.WriteBeginObject();
            Property(ref _writer, ref first, "name");
            _writer.WriteString(questClass != null && questClass.Name != null ? questClass.Name : string.Empty);
            Property(ref _writer, ref first, "state");
            _writer.WriteString(quest.CurrentState.ToString());
            if (quest.CurrentState == Quest.QuestState.InProgress)
            {
                Property(ref _writer, ref first, "phase");
                _writer.WriteInt32(quest.CurrentPhase);
            }
            _writer.WriteEndObject();
        }

        private static ClientInfo GetClient(int _entityId)
        {
            ConnectionManager connection = SingletonMonoBehaviour<ConnectionManager>.Instance;
            if (connection == null || connection.Clients == null)
            {
                return null;
            }
            return connection.Clients.ForEntityId(_entityId);
        }

        private static string PlatformId(EntityPlayer _player, ClientInfo _client)
        {
            try
            {
                PersistentPlayerData data = _player.PersistentPlayerData;
                if (data != null && data.PrimaryId != null)
                {
                    return data.PrimaryId.CombinedString;
                }
            }
            catch
            {
            }
            if (_client != null)
            {
                PlatformUserIdentifierAbs id = _client.InternalId;
                if (id != null)
                {
                    return id.CombinedString;
                }
            }
            return null;
        }

        private static string PlayerName(EntityPlayer _player)
        {
            string name = null;
            try
            {
                name = _player.PlayerDisplayName;
            }
            catch
            {
            }
            if (string.IsNullOrEmpty(name))
            {
                name = _player.EntityName;
            }
            return name ?? string.Empty;
        }

        private static string EntityName(Entity _entity)
        {
            if (_entity is EntityPlayer player)
            {
                string name = PlayerName(player);
                if (!string.IsNullOrEmpty(name))
                {
                    return name;
                }
            }
            if (_entity is EntityAlive alive && alive.EntityName != null)
            {
                return alive.EntityName;
            }
            return _entity.GetDebugName();
        }

        private static string PrefabName(EntityPlayer _player)
        {
            PrefabInstance prefab = _player.prefab;
            if (prefab != null && prefab.prefab != null)
            {
                return prefab.prefab.PrefabName;
            }
            return null;
        }

        private static void WriteNullableString(ref JsonWriter _writer, string _value)
        {
            if (_value == null)
            {
                _writer.WriteNull();
            }
            else
            {
                _writer.WriteString(_value);
            }
        }

        private static void WriteVector3(ref JsonWriter _writer, Vector3 _value)
        {
            bool first = true;
            _writer.WriteBeginObject();
            Property(ref _writer, ref first, "x");
            _writer.WriteSingle(_value.x);
            Property(ref _writer, ref first, "y");
            _writer.WriteSingle(_value.y);
            Property(ref _writer, ref first, "z");
            _writer.WriteSingle(_value.z);
            _writer.WriteEndObject();
        }

        private static void WriteVector3i(ref JsonWriter _writer, Vector3i _value)
        {
            bool first = true;
            _writer.WriteBeginObject();
            Property(ref _writer, ref first, "x");
            _writer.WriteInt32(_value.x);
            Property(ref _writer, ref first, "y");
            _writer.WriteInt32(_value.y);
            Property(ref _writer, ref first, "z");
            _writer.WriteInt32(_value.z);
            _writer.WriteEndObject();
        }

        private static void Property(ref JsonWriter _writer, ref bool _first, string _name)
        {
            if (!_first)
            {
                _writer.WriteValueSeparator();
            }
            _first = false;
            _writer.WritePropertyName(_name);
        }
    }
}
