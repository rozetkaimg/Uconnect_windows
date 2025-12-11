using System;
using System.Collections.Generic;
using Uconnect.Models;

namespace Uconnect.Services
{
    public static class BtConstants
    {
        public static readonly Guid SPP_UUID = Guid.Parse("00001101-0000-1000-8000-00805F9B34FB");
        public const string BATTERY_PROP_KEY = "{104EA319-6DF2-423B-B903-B05CE1477AF6} 2";

        public static readonly byte[] HEADER_TX = { 0xAA, 0xBB, 0xCC };
        public static readonly byte[] HEADER_RX = { 0xDD, 0xEE, 0xFF };
        public static readonly byte[] CMD_GET_STATE = { 0x01, 0x01, 0x00 };

        // ANC Commands
        public static readonly byte[] CMD_ANC_ON = { 0x09, 0x01, 0xB1 };
        public static readonly byte[] CMD_ANC_OFF = { 0x09, 0x01, 0xB0 };
        public static readonly byte[] CMD_TRANSPARENCY = { 0x09, 0x01, 0xB2 };

        public static readonly byte[] CMD_ANC_ADAPTIVE = { 0x09, 0x01, 0xD1 };
        public static readonly byte[] CMD_ANC_LIGHT = { 0x09, 0x01, 0xC1 };
        public static readonly byte[] CMD_ANC_MEDIUM = { 0x09, 0x01, 0xB1 };
        public static readonly byte[] CMD_ANC_DEEP = { 0x09, 0x01, 0xA1 };

        // GAME MODE (Inverted Logic stored here)
        public static readonly byte[] CMD_GAME_ON_1_RAW = { 0x08, 0x01, 0x01 };
        public static readonly byte[] CMD_GAME_ON_2_RAW = { 0x04, 0x01, 0x01 };
        public static readonly byte[] CMD_GAME_OFF_RAW = { 0x04, 0x01, 0x00 };
        public static readonly byte[] CMD_GAME_OFF_2_RAW = { 0x08, 0x01, 0x00 };

        public static readonly byte[] CMD_SPATIAL_ON = { 0x12, 0x01, 0x01 };
        public static readonly byte[] CMD_SPATIAL_OFF = { 0x12, 0x01, 0x00 };

        public static readonly byte[] CMD_DUAL_ON = { 0x06, 0x01, 0x01 };
        public static readonly byte[] CMD_DUAL_OFF = { 0x06, 0x01, 0x00 };

        public static readonly byte[] CMD_LDAC_ON = { 0x0B, 0x01, 0x01 };
        public static readonly byte[] CMD_LDAC_OFF = { 0x0B, 0x01, 0x00 };

        public static readonly byte[] CMD_LANG_ENGLISH = { 0x0C, 0x01, 0x00 };
        public static readonly byte[] CMD_LANG_CHINESE = { 0x0C, 0x01, 0x01 };
        public static readonly byte[] CMD_LANG_RING = { 0x0C, 0x01, 0x02 };

        public static readonly byte[] CMD_EQ_CLASSIC = { 0x05, 0x01, 0x00 };
        public static readonly byte[] CMD_EQ_JAZZ = { 0x05, 0x01, 0x01 };
        public static readonly byte[] CMD_EQ_ELECTRO = { 0x05, 0x01, 0x02 };
        public static readonly byte[] CMD_EQ_POP = { 0x05, 0x01, 0x03 };
        public static readonly byte[] CMD_EQ_CLASSICAL = { 0x05, 0x01, 0x04 };
        public static readonly byte[] CMD_EQ_ROCK = { 0x05, 0x01, 0x05 };
        public static readonly byte[] CMD_EQ_BASS = { 0x05, 0x01, 0x06 };
        public static readonly byte[] CMD_EQ_TREBLE = { 0x05, 0x01, 0x07 };

        public static List<ButtonActionItem> GetActionItems()
        {
            return new List<ButtonActionItem>
            {
                new ButtonActionItem { Name = "Нет", Code = 0x00 },
                new ButtonActionItem { Name = "Шумоподавление (ANC - 08)", Code = 0x08 },
                new ButtonActionItem { Name = "Игровой режим (Game - 07)", Code = 0x07 },
                new ButtonActionItem { Name = "Пространств. звук (Spatial - 0B)", Code = 0x0B }
            };
        }
    }
}