using System;
using System.Collections.Generic;
using System.Linq;
using GameNetcodeStuff;
using HarmonyLib;
using Unity.Collections;
using Unity.Netcode;
using SuitTailor;
using UnityEngine;

namespace ArmorTailorMod
{
    /// <summary>Armor on bodies in a lobby: each time Company Armor dresses a body, the pieces get that player's look.
    /// Your own looks come from <see cref="Mine"/>; everyone else's from the host, who keeps each player's share code and
    /// passes changes on (the way Suit Tailor shares worn suits). A player without the mod never sends one, and their
    /// armor keeps its own look.</summary>
    [HarmonyPatch]
    internal static class Wearers
    {
        const string MMine = "ArmorTailor.Mine", MTable = "ArmorTailor.Table";
        const int MaxCode = 4000;
        const float SendDelay = 0.5f;       // seconds after the last change before the looks are sent
        const int WriterHeadroom = 16;      // on top of the string itself (its length prefix)
        const int MaxMessageBytes = 1 << 16;
        static readonly Dictionary<ulong, string> table = new Dictionary<ulong, string>();
        static readonly Dictionary<ulong, LookSet> parsed = new Dictionary<ulong, LookSet>();
        /// <summary>What's drawn now, per player body and item: the painted look and the renderers showing it.</summary>
        static readonly Dictionary<(PlayerControllerB, string), (Slot slot, Renderer[] r)> drawn = new Dictionary<(PlayerControllerB, string), (Slot, Renderer[])>();
        static NetworkManager NM => NetworkManager.Singleton;
        static bool IsHost => NM != null && NM.IsServer;
        static float sendAt = -1;

        internal static void Init()
        {
            CompanyArmorMod.Api.Dressed += OnDressed;
            Mine.Changed += () => { sendAt = Time.unscaledTime + SendDelay; RedrawAll(); };
            Textures.Changed += () => sendAt = Time.unscaledTime + SendDelay;   // a texture of yours changed: its shared id did too
        }

        // ---------------- the lobby ----------------
        /// <summary>A lobby starts: the network is up by now, so this is where the two messages are hooked up and your
        /// looks are sent.</summary>
        [HarmonyPostfix, HarmonyPatch(typeof(StartOfRound), "Start")]
        static void Hook()
        {
            table.Clear(); parsed.Clear(); Clear();
            var cm = NM?.CustomMessagingManager;
            if (cm == null) return;
            cm.RegisterNamedMessageHandler(MMine, (sender, r) =>
            {
                if (!IsHost) return;
                r.ReadValueSafe(out string code);
                if (!Set(sender, code)) return;
                TexShare.HintIds(parsed[sender].Items.Values.SelectMany(l => l.TextureIds), sender);
                Broadcast($"{sender}={code}");
            });
            cm.RegisterNamedMessageHandler(MTable, (sender, r) =>
            {
                if (IsHost) return;
                r.ReadValueSafe(out string s);
                foreach (var entry in s.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var kv = entry.Split('=');
                    if (kv.Length == 2 && ulong.TryParse(kv[0], out var id)) Set(id, kv[1]);
                }
            });
            NM.OnClientConnectedCallback -= OnConnected;
            NM.OnClientConnectedCallback += OnConnected;
            NM.OnClientDisconnectCallback -= OnDisconnected;
            NM.OnClientDisconnectCallback += OnDisconnected;
            SendMine();
        }

        /// <summary>The lobby is closing: the messages and callbacks come off before the network goes, and the last
        /// lobby's looks and paint are let go.</summary>
        [HarmonyPrefix, HarmonyPatch(typeof(StartOfRound), "OnDestroy")]
        static void Unhook()
        {
            var cm = NM?.CustomMessagingManager;
            if (cm != null) { cm.UnregisterNamedMessageHandler(MMine); cm.UnregisterNamedMessageHandler(MTable); }
            if (NM != null) { NM.OnClientConnectedCallback -= OnConnected; NM.OnClientDisconnectCallback -= OnDisconnected; }
            table.Clear(); parsed.Clear(); Clear();
        }

        static void OnConnected(ulong client)
        {
            if (!IsHost || client == NM.LocalClientId) return;
            var all = string.Join(";", table.Select(kv => $"{kv.Key}={kv.Value}"));
            if (all.Length > 0) Send(MTable, client, all);
        }

        static void OnDisconnected(ulong client)
        {
            if (IsHost) { table.Remove(client); parsed.Remove(client); }
        }

        /// <summary>Every frame (from the plugin's pump): send this player's looks a moment after they change.</summary>
        internal static void Tick()
        {
            if (sendAt >= 0 && Time.unscaledTime >= sendAt) { sendAt = -1; SendMine(); }
            // bodies that went away: let their paint go
            foreach (var k in drawn.Where(kv => kv.Key.Item1 == null || kv.Value.r.All(r => r == null)).Select(kv => kv.Key).ToList())
            {
                drawn[k].slot.Destroy();
                drawn.Remove(k);
            }
        }

        static void SendMine()
        {
            if (NM == null || !NM.IsListening || NM.CustomMessagingManager == null) return;
            var code = Mine.Set.NetCode();
            if (IsHost) { Set(NM.LocalClientId, code); Broadcast($"{NM.LocalClientId}={code}"); }
            else Send(MMine, NetworkManager.ServerClientId, code);
        }

        static void Broadcast(string entries)
        {
            foreach (var c in NM.ConnectedClientsIds)
                if (c != NM.LocalClientId) Send(MTable, c, entries);
        }

        static void Send(string name, ulong to, string payload)
        {
            using (var w = new FastBufferWriter(FastBufferWriter.GetWriteSize(payload) + WriterHeadroom, Allocator.Temp, MaxMessageBytes))
            {
                w.WriteValueSafe(payload);
                NM.CustomMessagingManager.SendNamedMessage(name, to, w, NetworkDelivery.ReliableFragmentedSequenced);
            }
        }

        static bool Set(ulong client, string code)
        {
            if (code == null || code.Length > MaxCode || !LookSet.TryParse(code, out var s)) return false;
            table[client] = code;
            parsed[client] = s;
            foreach (var kv in drawn.ToList())
                if (kv.Key.Item1 != null && kv.Key.Item1.actualClientId == client && !IsMe(kv.Key.Item1)) Draw(kv.Key.Item1, kv.Key.Item2);
            return true;
        }

        static bool IsMe(PlayerControllerB p) => p != null && p == GameNetworkManager.Instance?.localPlayerController;

        /// <summary>A player's looks: your own, or what the host told us (null: none known).</summary>
        internal static LookSet LooksOf(PlayerControllerB p)
        {
            if (p == null) return null;
            if (IsMe(p)) return Mine.Set;
            return parsed.TryGetValue(p.actualClientId, out var s) ? s : null;
        }

        // ---------------- painting the bodies ----------------
        static void OnDressed(PlayerControllerB p, string id, Renderer[] r)
        {
            if (p == null || r == null) return;
            if (drawn.TryGetValue((p, id), out var old)) old.slot.Destroy();
            var slot = new Slot(id);
            slot.Ready = m => { foreach (var x in r) if (x != null && m != null) x.sharedMaterial = m; };
            drawn[(p, id)] = (slot, r);
            Draw(p, id);
        }

        static void Draw(PlayerControllerB p, string id)
        {
            if (!drawn.TryGetValue((p, id), out var d)) return;
            var look = Plugin.ShowOthers.Value || IsMe(p) ? LooksOf(p)?.Get(id) : null;
            d.slot.Want(look);
        }

        static void RedrawAll()
        {
            foreach (var k in drawn.Keys.ToList()) Draw(k.Item1, k.Item2);
        }

        static void Clear()
        {
            foreach (var d in drawn.Values) d.slot.Destroy();
            drawn.Clear();
        }

        /// <summary>For the self-test: the material drawing a player's item now (null: not drawn).</summary>
        internal static Material MaterialOn(PlayerControllerB p, string id) =>
            drawn.TryGetValue((p, id), out var d) ? d.r.FirstOrDefault(x => x != null)?.sharedMaterial : null;
        internal static void SettingChanged() => RedrawAll();
    }
}
