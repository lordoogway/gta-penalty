using System;
using System.Collections.Generic;
using System.IO;
using GTA;
using GTA.Native;

namespace mugging
{
    public static class PenaltyConfig
    {
        public static bool Enabled = true;
        public static int BustedLossPercent = 100;
        public static int WastedLossPercent = 50;

        public static void Load()
        {
            try
            {
                string iniPath = Path.Combine("scripts", "Penalties.ini");
                if (!File.Exists(iniPath)) return;

                ScriptSettings s = ScriptSettings.Load(iniPath);
                if (s == null) return;

                Enabled = s.GetValue<bool>("General", "Enabled", Enabled);
                BustedLossPercent = Clamp(s.GetValue<int>("General", "BustedLossPercent", BustedLossPercent), 0, 100);
                WastedLossPercent = Clamp(s.GetValue<int>("General", "WastedLossPercent", WastedLossPercent), 0, 100);
            }
            catch (Exception ex)
            {
                PenaltyLog.Write("Config load failed: " + ex.Message);
            }
        }

        private static int Clamp(int val, int min, int max)
        {
            if (val < min) return min;
            if (val > max) return max;
            return val;
        }
    }

    public static class PenaltyLog
    {
        private static readonly HashSet<string> seen = new HashSet<string>();

        public static void Write(string msg)
        {
            try
            {
                if (!seen.Add(msg)) return;
                Directory.CreateDirectory("scripts");
                File.AppendAllText(
                    Path.Combine("scripts", "Penalties.log"),
                    DateTime.Now.ToString("HH:mm:ss") + "  " + msg + Environment.NewLine
                );
            }
            catch { }
        }
    }

    public class PenaltyEngine
    {
        private enum PendingPenalty { None, Busted, Wasted }

        private PendingPenalty pending = PendingPenalty.None;
        private int cashBeforeIncident = 0;

        public void Update()
        {
            if (!PenaltyConfig.Enabled) return;

            Ped me = Game.Player.Character;
            if (me == null || !me.Exists()) return;

            bool isBusted = Function.Call<bool>(GTA.Native.Hash.IS_PLAYER_BEING_ARRESTED, Game.Player.Handle, true)
                         || Function.Call<bool>(GTA.Native.Hash.IS_PLAYER_BEING_ARRESTED, Game.Player.Handle, false);
            bool isDead = me.IsDead;

            if (pending == PendingPenalty.None)
            {
                if (isBusted)
                {
                    pending = PendingPenalty.Busted;
                    cashBeforeIncident = Game.Player.Money;
                }
                else if (isDead)
                {
                    pending = PendingPenalty.Wasted;
                    cashBeforeIncident = Game.Player.Money;
                }
                return;
            }

            bool screenFadedIn = Function.Call<bool>(GTA.Native.Hash.IS_SCREEN_FADED_IN);
            if (!isBusted && !isDead && screenFadedIn && Game.Player.CanControlCharacter)
            {
                ApplyPenalty();
                pending = PendingPenalty.None;
                cashBeforeIncident = 0;
            }
        }

        private void ApplyPenalty()
        {
            if (cashBeforeIncident <= 0) return;

            int percent = (pending == PendingPenalty.Busted)
                ? PenaltyConfig.BustedLossPercent
                : PenaltyConfig.WastedLossPercent;

            int loss = (int)((long)cashBeforeIncident * percent / 100L);
            int targetCash = Math.Max(0, cashBeforeIncident - loss);

            Game.Player.Money = Math.Min(Game.Player.Money, targetCash);
        }
    }

    public class PenaltyScript : Script
    {
        private readonly PenaltyEngine engine;

        public PenaltyScript()
        {
            PenaltyConfig.Load();
            engine = new PenaltyEngine();
            Tick += OnTick;
            Interval = 0;
        }

        private void OnTick(object sender, EventArgs e)
        {
            try
            {
                engine.Update();
            }
            catch (Exception ex)
            {
                PenaltyLog.Write("Update error: " + ex);
            }
        }
    }
}