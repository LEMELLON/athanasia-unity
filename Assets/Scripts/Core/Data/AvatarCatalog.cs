using System;
using System.Collections.Generic;
using Athanasia.Core.Models;

namespace Athanasia.Core.Data
{
    /// <summary>
    /// Verbatim 8 Filipino mythology hero presets from DEFAULT_AVATARS in src/game/roomService.ts
    /// and the 5 canonical realms from src/data/canonicalMap.ts with Unity tabletop theme colors.
    /// </summary>
    public static class AvatarCatalog
    {
        public static readonly IReadOnlyList<AvatarPreset> DefaultAvatars = new List<AvatarPreset>
        {
            new AvatarPreset
            {
                Id = "datu",
                Name = "Datu",
                Title = "Pinuno ng Pamayanan",
                Description = "May gintong putong at mahinahong talino sa pamumuno.",
                Color = "#f59e0b",
                Initial = "D",
                IconBg = "from-amber-600 to-amber-800",
            },
            new AvatarPreset
            {
                Id = "babaylan",
                Name = "Babaylan",
                Title = "Tagapamagitan sa mga Anito",
                Description = "Nakaririnig ng bulong ng hangin at gumagamot sa diwa.",
                Color = "#10b981",
                Initial = "B",
                IconBg = "from-emerald-600 to-teal-800",
            },
            new AvatarPreset
            {
                Id = "mandirigma",
                Name = "Mandirigma",
                Title = "Hawak ang Kampilan",
                Description = "Bihasa sa pagtatanggol at matatag sa anumang panganib.",
                Color = "#ef4444",
                Initial = "M",
                IconBg = "from-red-600 to-rose-800",
            },
            new AvatarPreset
            {
                Id = "katalonan",
                Name = "Katalonan",
                Title = "Banal na Katalonan",
                Description = "Tagapangalaga ng sinaunang orasyon at mga agimat.",
                Color = "#8b5cf6",
                Initial = "K",
                IconBg = "from-purple-600 to-indigo-800",
            },
            new AvatarPreset
            {
                Id = "diwata",
                Name = "Diwata",
                Title = "Bantay ng Kagubatan",
                Description = "May liwanag ng kababalaghan at proteksyon ng kalikasan.",
                Color = "#06b6d4",
                Initial = "W",
                IconBg = "from-cyan-600 to-blue-800",
            },
            new AvatarPreset
            {
                Id = "lakan",
                Name = "Lakan",
                Title = "Panginoong Magiting",
                Description = "Dangal ng karagatan at tagapagtanggol ng baybayin.",
                Color = "#3b82f6",
                Initial = "L",
                IconBg = "from-blue-600 to-indigo-900",
            },
            new AvatarPreset
            {
                Id = "maginoo",
                Name = "Maginoo",
                Title = "Paham ng Karunungan",
                Description = "Nagtataglay ng talaan ng kasaysayan at mga hiwaga.",
                Color = "#d97706",
                Initial = "G",
                IconBg = "from-amber-500 to-orange-800",
            },
            new AvatarPreset
            {
                Id = "manlalakbay",
                Name = "Manlalakbay",
                Title = "Lagalag ng Apat na Lupain",
                Description = "Maliksi at walang takot sa matatarik na daan ng Talvaris.",
                Color = "#14b8a6",
                Initial = "N",
                IconBg = "from-teal-600 to-emerald-900",
            },
        };

        public static readonly IReadOnlyList<RealmDefinition> CANONICAL_REALMS = new List<RealmDefinition>
        {
            new RealmDefinition
            {
                Id = "realm_talvaris",
                Name = "Talvaris",
                Element = "Earth",
                Color = "#3E6B24",
                AccentColor = "#34d399",
                Description = "The Verdant Realm of Stone, Roots, and Ancient Fortitude.",
            },
            new RealmDefinition
            {
                Id = "realm_alabarya",
                Name = "Liyabarya",
                Element = "Fire",
                Color = "#A82424",
                AccentColor = "#f87171",
                Description = "The Scorched Forge of Ember, Ash, and Blazing Trials.",
            },
            new RealmDefinition
            {
                Id = "realm_alonawon",
                Name = "Alonawon",
                Element = "Water",
                Color = "#2C3E82",
                AccentColor = "#38bdf8",
                Description = "The Abyssal Depths of Currents, Tides, and Silent Mystery.",
            },
            new RealmDefinition
            {
                Id = "realm_himaraya",
                Name = "Himaraya",
                Element = "Air",
                Color = "#C9D3DC",
                AccentColor = "#c084fc",
                Description = "The Celestial Peaks of Tempest Winds and Floating Sanctuaries.",
            },
            new RealmDefinition
            {
                Id = "realm_aetherya",
                Name = "Aetherya",
                Element = "Aether",
                Color = "#5D3B82",
                AccentColor = "#fbbf24",
                Description = "The Final Sanctuary: Seat of the Huling Hamon.",
            },
        };

        public static AvatarPreset GetAvatarById(string id)
        {
            if (string.IsNullOrEmpty(id)) return DefaultAvatars[0];
            for (int i = 0; i < DefaultAvatars.Count; i++)
            {
                if (string.Equals(DefaultAvatars[i].Id, id, StringComparison.OrdinalIgnoreCase))
                    return DefaultAvatars[i];
            }
            return DefaultAvatars[0];
        }

        public static RealmDefinition GetRealmById(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < CANONICAL_REALMS.Count; i++)
            {
                if (string.Equals(CANONICAL_REALMS[i].Id, id, StringComparison.OrdinalIgnoreCase))
                    return CANONICAL_REALMS[i];
            }
            return null;
        }
    }
}
