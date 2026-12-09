using System;
using System.Collections.Generic;
using Athanasia.Core.Models;

namespace Athanasia.Core.Data
{
    /// <summary>
    /// Verbatim 1:1 C# port of src/game/cardsData.ts and DEFAULT_HOST_OPTIONS from src/game/gameEngine.ts.
    /// </summary>
    public static class CardsDatabase
    {
        /// <summary>
        /// 30 Kapalaran cards preserved from GDD V0.6 Section 15.1.
        /// 15 unique titles x 2 variants each = 30 cards total.
        /// </summary>
        public static readonly IReadOnlyList<KapalaranCard> KapalaranCards = new List<KapalaranCard>
        {
            // 1 & 2: Puno ng Pagpili
            new KapalaranCard
            {
                Id = 1,
                Title = "Puno ng Pagpili",
                Variant = 1,
                FlavorText = "Nahati ang landas sa magkabilang panig ng isang malaking punong akasya na may dalawang pangunahing katawan.",
                PrintedEffect = "Kumuha ng 1 Biyaya Card, ngunit umatras ng 1 puwesto.",
                Steps = new List<KapalaranStep>
                {
                    new KapalaranStep { Type = KapalaranStepType.draw, Deck = "biyaya", Count = 1 },
                    new KapalaranStep { Type = KapalaranStepType.move, Delta = -1 },
                },
                DrawsBiyaya = true,
            },
            new KapalaranCard
            {
                Id = 2,
                Title = "Puno ng Pagpili",
                Variant = 2,
                FlavorText = "Nahati ang landas sa magkabilang panig ng isang malaking punong akasya na may dalawang pangunahing katawan.",
                PrintedEffect = "Sumulong ng 2 puwesto.",
                Steps = new List<KapalaranStep>
                {
                    new KapalaranStep { Type = KapalaranStepType.move, Delta = 2 },
                },
            },

            // 3 & 4: Ang Sigwa ng Karimlan
            new KapalaranCard
            {
                Id = 3,
                Title = "Ang Sigwa ng Karimlan",
                Variant = 1,
                FlavorText = "May mga bugso ng madilim at tiwaling hamog na gumagapang mula sa hangganan ng lupain.",
                PrintedEffect = "Umatras ng 3 puwesto.",
                Steps = new List<KapalaranStep>
                {
                    new KapalaranStep { Type = KapalaranStepType.move, Delta = -3 },
                },
            },
            new KapalaranCard
            {
                Id = 4,
                Title = "Ang Sigwa ng Karimlan",
                Variant = 2,
                FlavorText = "May mga bugso ng madilim at tiwaling hamog na gumagapang mula sa hangganan ng lupain.",
                PrintedEffect = "Manatili sa iyong puwesto at kumuha ng 1 Biyaya Card.",
                Steps = new List<KapalaranStep>
                {
                    new KapalaranStep { Type = KapalaranStepType.draw, Deck = "biyaya", Count = 1 },
                },
                DrawsBiyaya = true,
            },

            // 5 & 6: Gintong Butil
            new KapalaranCard
            {
                Id = 5,
                Title = "Gintong Butil",
                Variant = 1,
                FlavorText = "May nakita kang kumikinang na gintong bao sa ilalim ng isang nabubulok na troso.",
                PrintedEffect = "Sumulong ng 1 puwesto.",
                Steps = new List<KapalaranStep>
                {
                    new KapalaranStep { Type = KapalaranStepType.move, Delta = 1 },
                },
            },
            new KapalaranCard
            {
                Id = 6,
                Title = "Gintong Butil",
                Variant = 2,
                FlavorText = "May nakita kang kumikinang na gintong bao sa ilalim ng isang nabubulok na troso.",
                PrintedEffect = "Kumuha ng 1 Biyaya Card.",
                Steps = new List<KapalaranStep>
                {
                    new KapalaranStep { Type = KapalaranStepType.draw, Deck = "biyaya", Count = 1 },
                },
                DrawsBiyaya = true,
            },

            // 7 & 8: Hula ng Manghuhula
            new KapalaranCard
            {
                Id = 7,
                Title = "Hula ng Manghuhula",
                Variant = 1,
                FlavorText = "May isang manghuhula mula sa nayon na lumitaw sa gitna ng hamog",
                PrintedEffect = "Umatras ng 2 puwesto",
                Steps = new List<KapalaranStep>
                {
                    new KapalaranStep { Type = KapalaranStepType.move, Delta = -2 },
                },
            },
            new KapalaranCard
            {
                Id = 8,
                Title = "Hula ng Manghuhula",
                Variant = 2,
                FlavorText = "May isang manghuhula mula sa nayon na lumitaw sa gitna ng hamog",
                PrintedEffect = "Kumuha ng 2 Biyaya Card",
                Steps = new List<KapalaranStep>
                {
                    new KapalaranStep { Type = KapalaranStepType.draw, Deck = "biyaya", Count = 2 },
                },
                DrawsBiyaya = true,
            },

            // 9 & 10: Bigat ng Dala
            new KapalaranCard
            {
                Id = 9,
                Title = "Bigat ng Dala",
                Variant = 1,
                FlavorText = "Nabuksan ang iyong bag habang umaakyat sa matarik at mabatong daan.",
                PrintedEffect = "Sumulong ng 2 puwesto, ngunit isuko ang 1 Biyaya Card.",
                Steps = new List<KapalaranStep>
                {
                    new KapalaranStep { Type = KapalaranStepType.surrender, Deck = "biyaya", Count = 1 },
                    new KapalaranStep { Type = KapalaranStepType.move, Delta = 2 },
                },
                GivesOrTakesBiyaya = true,
            },
            new KapalaranCard
            {
                Id = 10,
                Title = "Bigat ng Dala",
                Variant = 2,
                FlavorText = "Nabuksan ang iyong bag habang umaakyat sa matarik at mabatong daan.",
                PrintedEffect = "Lumaktaw sa susunod na turno",
                Steps = new List<KapalaranStep>
                {
                    new KapalaranStep { Type = KapalaranStepType.skipNextTurn, Count = 1 },
                },
            },

            // 11 & 12: Anino sa Balete
            new KapalaranCard
            {
                Id = 11,
                Title = "Anino sa Balete",
                Variant = 1,
                FlavorText = "Napakalaking aninong humiwalay mula sa mga sanga ng balete.",
                PrintedEffect = "Umatras ng 3 puwesto.",
                Steps = new List<KapalaranStep>
                {
                    new KapalaranStep { Type = KapalaranStepType.move, Delta = -3 },
                },
            },
            new KapalaranCard
            {
                Id = 12,
                Title = "Anino sa Balete",
                Variant = 2,
                FlavorText = "Napakalaking aninong humiwalay mula sa mga sanga ng balete.",
                PrintedEffect = "Kumuha ng 1 Biyaya Card.",
                Steps = new List<KapalaranStep>
                {
                    new KapalaranStep { Type = KapalaranStepType.draw, Deck = "biyaya", Count = 1 },
                },
                DrawsBiyaya = true,
            },

            // 13 & 14: Lason sa Tubig
            new KapalaranCard
            {
                Id = 13,
                Title = "Lason sa Tubig",
                Variant = 1,
                FlavorText = "Isang mapait at malabong imbakan ng tubig-tabang.",
                PrintedEffect = "Lumaktaw sa susunod na turno",
                Steps = new List<KapalaranStep>
                {
                    new KapalaranStep { Type = KapalaranStepType.skipNextTurn, Count = 1 },
                },
            },
            new KapalaranCard
            {
                Id = 14,
                Title = "Lason sa Tubig",
                Variant = 2,
                FlavorText = "Isang mapait at malabong imbakan ng tubig-tabang.",
                PrintedEffect = "Kumuha ng 1 Biyaya Card.",
                Steps = new List<KapalaranStep>
                {
                    new KapalaranStep { Type = KapalaranStepType.draw, Deck = "biyaya", Count = 1 },
                },
                DrawsBiyaya = true,
            },

            // 15 & 16: Batis ng Katotohanan
            new KapalaranCard
            {
                Id = 15,
                Title = "Batis ng Katotohanan",
                Variant = 1,
                FlavorText = "Bukal na tila sumasalamin sa iyong mga nakatagong hangarin.",
                PrintedEffect = "Umatras ng 1 puwesto.",
                Steps = new List<KapalaranStep>
                {
                    new KapalaranStep { Type = KapalaranStepType.move, Delta = -1 },
                },
            },
            new KapalaranCard
            {
                Id = 16,
                Title = "Batis ng Katotohanan",
                Variant = 2,
                FlavorText = "Bukal na tila sumasalamin sa iyong mga nakatagong hangarin.",
                PrintedEffect = "Kumuha ng 1 Kapalaran Card.",
                Steps = new List<KapalaranStep>
                {
                    new KapalaranStep { Type = KapalaranStepType.drawKapalaran, MaxExtra = 1 },
                },
            },

            // 17 & 18: Ang Hanging Amihan
            new KapalaranCard
            {
                Id = 17,
                Title = "Ang Hanging Amihan",
                Variant = 1,
                FlavorText = "Ang malakas na hangin mula sa matataas na bangin.",
                PrintedEffect = "Manatili sa iyong puwesto",
                Steps = new List<KapalaranStep>
                {
                    new KapalaranStep { Type = KapalaranStepType.none },
                },
            },
            new KapalaranCard
            {
                Id = 18,
                Title = "Ang Hanging Amihan",
                Variant = 2,
                FlavorText = "Ang malakas na hangin mula sa matataas na bangin.",
                PrintedEffect = "Sumulong ng 3 puwesto at umatras ng 2 puwesto",
                Steps = new List<KapalaranStep>
                {
                    new KapalaranStep { Type = KapalaranStepType.move, Delta = 1 }, // Net +1 [DECIDED], flagged needs-clarification
                },
                IsFlaggedNeedsClarification = true,
            },

            // 19 & 20: Ang Mangkukulam
            new KapalaranCard
            {
                Id = 19,
                Title = "Ang Mangkukulam",
                Variant = 1,
                FlavorText = "May usok na nagmumula sa isang liblib na kubo.",
                PrintedEffect = "Sumulong ng 1 puwesto",
                Steps = new List<KapalaranStep>
                {
                    new KapalaranStep { Type = KapalaranStepType.move, Delta = 1 },
                },
            },
            new KapalaranCard
            {
                Id = 20,
                Title = "Ang Mangkukulam",
                Variant = 2,
                FlavorText = "May usok na nagmumula sa isang liblib na kubo.",
                PrintedEffect = "Kumuha ng 1 Kapalaran Card.",
                Steps = new List<KapalaranStep>
                {
                    new KapalaranStep { Type = KapalaranStepType.drawKapalaran, MaxExtra = 1 },
                },
            },

            // 21 & 22: Ang Alikabok
            new KapalaranCard
            {
                Id = 21,
                Title = "Ang Alikabok",
                Variant = 1,
                FlavorText = "Pagpaikot ng makapal na alikabok na tumatakip sa iyong paningin.",
                PrintedEffect = "Umatras ng 2 puwesto.",
                Steps = new List<KapalaranStep>
                {
                    new KapalaranStep { Type = KapalaranStepType.move, Delta = -2 },
                },
            },
            new KapalaranCard
            {
                Id = 22,
                Title = "Ang Alikabok",
                Variant = 2,
                FlavorText = "Pagpaikot ng makapal na alikabok na tumatakip sa iyong paningin.",
                PrintedEffect = "Lumaktaw sa susunod na turno",
                Steps = new List<KapalaranStep>
                {
                    new KapalaranStep { Type = KapalaranStepType.skipNextTurn, Count = 1 },
                },
            },

            // 23 & 24: Talahibang Ligaw
            new KapalaranCard
            {
                Id = 23,
                Title = "Talahibang Ligaw",
                Variant = 1,
                FlavorText = "Nakaharang sa landas ang matataas at matatalim na talahib.",
                PrintedEffect = "Sumulong ng 3 puwesto, at magbigay ng 1 Biyaya Card",
                Steps = new List<KapalaranStep>
                {
                    new KapalaranStep { Type = KapalaranStepType.move, Delta = 3 },
                    new KapalaranStep { Type = KapalaranStepType.give, Deck = "biyaya", Count = 1 },
                },
                GivesOrTakesBiyaya = true,
            },
            new KapalaranCard
            {
                Id = 24,
                Title = "Talahibang Ligaw",
                Variant = 2,
                FlavorText = "Nakaharang sa landas ang matataas at matatalim na talahib.",
                PrintedEffect = "Sumulong ng 1 puwesto",
                Steps = new List<KapalaranStep>
                {
                    new KapalaranStep { Type = KapalaranStepType.move, Delta = 1 },
                },
            },

            // 25 & 26: Pulang Alitaptap
            new KapalaranCard
            {
                Id = 25,
                Title = "Pulang Alitaptap",
                Variant = 1,
                FlavorText = "Napapalibutan ng alitaptap na may kakaibang pulang liwanag",
                PrintedEffect = "Magbigay ng 1 Biyaya Card kung mayroon ka",
                Steps = new List<KapalaranStep>
                {
                    new KapalaranStep { Type = KapalaranStepType.give, Deck = "biyaya", Count = 1 },
                },
                GivesOrTakesBiyaya = true,
            },
            new KapalaranCard
            {
                Id = 26,
                Title = "Pulang Alitaptap",
                Variant = 2,
                FlavorText = "Napapalibutan ng alitaptap na may kakaibang pulang liwanag",
                PrintedEffect = "Lampasan ang susunod na panganib",
                Steps = new List<KapalaranStep>
                {
                    new KapalaranStep { Type = KapalaranStepType.disabled, Reason = "Disabled until panganib is defined per GDD [DECIDED]" },
                },
                IsDisabled = true, // Never drawn / appears
            },

            // 27 & 28: Lumang Libingan
            new KapalaranCard
            {
                Id = 27,
                Title = "Lumang Libingan",
                Variant = 1,
                FlavorText = "Nakita mo ang isang puntod na nababalutan ng lumot",
                PrintedEffect = "Umatras ng 3 puwesto",
                Steps = new List<KapalaranStep>
                {
                    new KapalaranStep { Type = KapalaranStepType.move, Delta = -3 },
                },
            },
            new KapalaranCard
            {
                Id = 28,
                Title = "Lumang Libingan",
                Variant = 2,
                FlavorText = "Nakita mo ang isang puntod na nababalutan ng lumot",
                PrintedEffect = "Kumuha ng 1 Biyaya Card",
                Steps = new List<KapalaranStep>
                {
                    new KapalaranStep { Type = KapalaranStepType.draw, Deck = "biyaya", Count = 1 },
                },
                DrawsBiyaya = true,
            },

            // 29 & 30: Silaw ng Sirena
            new KapalaranCard
            {
                Id = 29,
                Title = "Silaw ng Sirena",
                Variant = 1,
                FlavorText = "Isang nakabibighaning awit ang umaalingawngaw sa ibabaw ng ilog",
                PrintedEffect = "Sumulong ng 1 puwesto",
                Steps = new List<KapalaranStep>
                {
                    new KapalaranStep { Type = KapalaranStepType.move, Delta = 1 },
                },
            },
            new KapalaranCard
            {
                Id = 30,
                Title = "Silaw ng Sirena",
                Variant = 2,
                FlavorText = "Isang nakabibighaning awit ang umaalingawngaw sa ibabaw ng ilog",
                PrintedEffect = "Umatras ng 2 puwesto, at kumuha ng 1 Biyaya Card",
                Steps = new List<KapalaranStep>
                {
                    new KapalaranStep { Type = KapalaranStepType.move, Delta = -2 },
                    new KapalaranStep { Type = KapalaranStepType.draw, Deck = "biyaya", Count = 1 },
                },
                DrawsBiyaya = true,
            },
        };

        /// <summary>
        /// 7 Biyaya cards preserved from GDD V0.6 Section 6.2 & 15.2.
        /// </summary>
        public static readonly IReadOnlyDictionary<BiyayaCardId, BiyayaCard> BiyayaCards =
            new Dictionary<BiyayaCardId, BiyayaCard>
            {
                [BiyayaCardId.ISA_PA] = new BiyayaCard
                {
                    Id = BiyayaCardId.ISA_PA,
                    Name = "ISA PA",
                    PrintedText = "Magkaroon ng isa pang turno pagkatapos ng kasalukuyang turno",
                    Summary = "Take one extra turn after this turn ends (cannot be chained).",
                    TargetRequired = false,
                    IsReaction = false,
                    RuleTag = "[DECIDED]",
                },
                [BiyayaCardId.SANGGA] = new BiyayaCard
                {
                    Id = BiyayaCardId.SANGGA,
                    Name = "SANGGA",
                    PrintedText = "Protektahan ang sarili laban sa isang negatibong epekto ng kard",
                    Summary = "Reaction card: Cancels one negative Kapalaran/Biyaya effect aimed at you, or the Anino's haunt.",
                    TargetRequired = false,
                    IsReaction = true,
                    RuleTag = "[DECIDED]",
                },
                [BiyayaCardId.LAKTAW] = new BiyayaCard
                {
                    Id = BiyayaCardId.LAKTAW,
                    Name = "LAKTAW",
                    PrintedText = "Ang susunod na manlalaro ay lalaktaw sa kaniyang turno",
                    Summary = "Next player in turn order adds 1 to their skip counter.",
                    TargetRequired = false,
                    IsReaction = false,
                    RuleTag = "[DECIDED]",
                },
                [BiyayaCardId.BALIKTAD] = new BiyayaCard
                {
                    Id = BiyayaCardId.BALIKTAD,
                    Name = "BALIKTAD",
                    PrintedText = "Baligtarin ang direksiyon ng paggalaw ng lahat ng manlalaro",
                    Summary = "Reverses turn order (like Uno reverse). Tokens still advance forward.",
                    TargetRequired = false,
                    IsReaction = false,
                    RuleTag = "[DECIDED]",
                },
                [BiyayaCardId.PALIT_ANYO] = new BiyayaCard
                {
                    Id = BiyayaCardId.PALIT_ANYO,
                    Name = "PALIT ANYO",
                    PrintedText = "Makipagpalit ng puwesto sa isang manlalarong nasa kaparehong lupain",
                    Summary = "Swap positions with a player in the same realm. Tiles trigger on each player's own next turn.",
                    TargetRequired = true,
                    IsReaction = false,
                    RuleTag = "[DECIDED]",
                },
                [BiyayaCardId.DAGDAG_HAKBANG] = new BiyayaCard
                {
                    Id = BiyayaCardId.DAGDAG_HAKBANG,
                    Name = "DAGDAG HAKBANG",
                    PrintedText = "Sumulong ng dalawang karagdagang puwesto",
                    Summary = "Move two extra spaces forward. Only the space where you finally stop triggers.",
                    TargetRequired = false,
                    IsReaction = false,
                    RuleTag = "[DECIDED]",
                },
                [BiyayaCardId.HATAK] = new BiyayaCard
                {
                    Id = BiyayaCardId.HATAK,
                    Name = "HATAK",
                    PrintedText = "Ilipat ang isang manlalaro sa puwestong kinaroroonan mo sa kaparehong lupain.",
                    Summary = "Pull another player in the same realm to your space (cannot cross locked gate). Tile triggers on their next turn.",
                    TargetRequired = true,
                    IsReaction = false,
                    RuleTag = "[DECIDED]",
                },
            };

        /// <summary>
        /// 6 Sumpa cards preserved from GDD V0.6 Section 15.3.
        /// Exactly 6 cards (duplicate Tikbalang removed per [DECIDED]).
        /// </summary>
        public static readonly IReadOnlyList<SumpaCard> SumpaCards = new List<SumpaCard>
        {
            new SumpaCard
            {
                Identity = SumpaIdentity.BAKUNAWA,
                ClueText = "Napapanaginipan kong nilalamon ng isang higanteng ahas ang langit",
                RuleTag = "[DECIDED]",
            },
            new SumpaCard
            {
                Identity = SumpaIdentity.KAPRE,
                ClueText = "Amoy tabako ang hininga ko kahit hindi ako naninigarilyo",
                RuleTag = "[DECIDED]",
            },
            new SumpaCard
            {
                Identity = SumpaIdentity.MANANANGGAL,
                ClueText = "Bago mag-umaga, kailangan kong hanapin ang iniwan ko",
                RuleTag = "[DECIDED]",
            },
            new SumpaCard
            {
                Identity = SumpaIdentity.TIKBALANG,
                ClueText = "Kapag baligtad lamang ang suot kong damit ko matatagpuan ang daan",
                RuleTag = "[DECIDED]",
            },
            new SumpaCard
            {
                Identity = SumpaIdentity.TIYANAK,
                ClueText = "May iyak ng sanggol sa gubat na ako lamang ang pinagmumulan",
                RuleTag = "[DECIDED]",
            },
            new SumpaCard
            {
                Identity = SumpaIdentity.DUWENDE,
                ClueText = "Sumasakit ang katawan ko kapag may nakalimot magsabi ng \"tabi-tabi po\"",
                RuleTag = "[DECIDED]",
            },
        };

        /// <summary>
        /// 16 Pahiwatig cards preserved from GDD V0.6 Section 15.4.
        /// Clues #3, #6, #10, #12, #14 have tagged answer keys.
        /// Other 11 clues are flagged "in_progress" with host confirmation per [DECIDED].
        /// </summary>
        public static readonly IReadOnlyList<PahiwatigCard> PahiwatigCards = new List<PahiwatigCard>
        {
            new PahiwatigCard
            {
                Id = 1,
                PrintedQuestion = "Sino ang hindi tumatanda?",
                Dots = 6,
                KeyStatus = "in_progress",
                RuleTag = "[DECIDED]",
            },
            new PahiwatigCard
            {
                Id = 2,
                PrintedQuestion = "Sino ang nanlilinlang sa mga maawain?",
                Dots = 6,
                KeyStatus = "in_progress",
                RuleTag = "[DECIDED]",
            },
            new PahiwatigCard
            {
                Id = 3,
                PrintedQuestion = "Sino ang pinagmumulan ng iyak sa gubat?",
                Dots = 6,
                AnswerKey = SumpaIdentity.TIYANAK,
                KeyStatus = "tagged",
                RuleTag = "[DECIDED]",
            },
            new PahiwatigCard
            {
                Id = 4,
                PrintedQuestion = "Sino ang sinusundan ng matandang bata lamang ang nakakakita?",
                Dots = 5,
                KeyStatus = "in_progress",
                RuleTag = "[DECIDED]",
            },
            new PahiwatigCard
            {
                Id = 5,
                PrintedQuestion = "Sino ang nag-iiwan ng punso saan man humiga?",
                Dots = 5,
                KeyStatus = "in_progress",
                RuleTag = "[DECIDED]",
            },
            new PahiwatigCard
            {
                Id = 6,
                PrintedQuestion = "Sino ang sumasakit ang katawan kapag walang nagpaalam sa lupa?",
                Dots = 5,
                AnswerKey = SumpaIdentity.DUWENDE,
                KeyStatus = "tagged",
                RuleTag = "[DECIDED]",
            },
            new PahiwatigCard
            {
                Id = 7,
                PrintedQuestion = "Sino ang dahilan ng pagkaligaw ng mga manlalakbay?",
                Dots = 4,
                KeyStatus = "in_progress",
                RuleTag = "[DECIDED]",
            },
            new PahiwatigCard
            {
                Id = 8,
                PrintedQuestion = "Sino ang amoy usok ang hininga?",
                Dots = 4,
                KeyStatus = "in_progress",
                RuleTag = "[DECIDED]",
            },
            new PahiwatigCard
            {
                Id = 9,
                PrintedQuestion = "Sino ang napapayapa ng kalansing ng kaldero at kawali?",
                Dots = 3,
                KeyStatus = "in_progress",
                RuleTag = "[DECIDED]",
            },
            new PahiwatigCard
            {
                Id = 10,
                PrintedQuestion = "Sino ang nananaginip ng ahas na lumalamon sa buwan?",
                Dots = 3,
                AnswerKey = SumpaIdentity.BAKUNAWA,
                KeyStatus = "tagged",
                RuleTag = "[DECIDED]",
            },
            new PahiwatigCard
            {
                Id = 11,
                PrintedQuestion = "Sino ang may itinatago sa kanyang likod?",
                Dots = 2,
                KeyStatus = "in_progress",
                RuleTag = "[DECIDED]",
            },
            new PahiwatigCard
            {
                Id = 12,
                PrintedQuestion = "Sino ang kailangang bumalik sa iniwan niya bago sumikat ang araw?",
                Dots = 2,
                AnswerKey = SumpaIdentity.MANANANGGAL,
                KeyStatus = "tagged",
                RuleTag = "[DECIDED]",
            },
            new PahiwatigCard
            {
                Id = 13,
                PrintedQuestion = "Sino ang buo lamang sa liwanag ng araw?",
                Dots = 2,
                KeyStatus = "in_progress",
                RuleTag = "[DECIDED]",
            },
            new PahiwatigCard
            {
                Id = 14,
                PrintedQuestion = "Sino ang kailangang magsuot ng damit nang pabaligtad upang makita ang daan?",
                Dots = 1,
                AnswerKey = SumpaIdentity.TIKBALANG,
                KeyStatus = "tagged",
                RuleTag = "[DECIDED]",
            },
            new PahiwatigCard
            {
                Id = 15,
                PrintedQuestion = "Sino ang nakaririnig ng yabag ng kabayo ngunit walang nakikitang sakay?",
                Dots = 1,
                KeyStatus = "in_progress",
                RuleTag = "[DECIDED]",
            },
            new PahiwatigCard
            {
                Id = 16,
                PrintedQuestion = "Sino ang laging napapabalik sa kanyang pinagsimulan?",
                Dots = 1,
                KeyStatus = "in_progress",
                RuleTag = "[DECIDED]",
            },
        };

        /// <summary>
        /// Pagsubok Challenge Cards.
        /// Labeled visibly with [TEST CONTENT] per GDD Rule 0.2 & 15.6.
        /// </summary>
        public static readonly IReadOnlyList<PagsubokCard> PagsubokCards = new List<PagsubokCard>
        {
            new PagsubokCard
            {
                Id = "pagsubok_1",
                Prompt = "[TEST CONTENT] Pagsubok ng Talvaris: Ayon sa alamat ng mga Bathala, anong nilalang ang nagbabantay sa mga puno ng Balete?",
                SampleAnswer = "Kapre",
                TimeLimitSec = 45,
                IsTestContentPlaceholder = true,
            },
            new PagsubokCard
            {
                Id = "pagsubok_2",
                Prompt = "[TEST CONTENT] Bugtong ng Liyabarya: 'Kay lapit-lapit na sa mata, di mo pa rin makita.' Ano ito?",
                SampleAnswer = "Tenga / Mata",
                TimeLimitSec = 30,
                IsTestContentPlaceholder = true,
            },
            new PagsubokCard
            {
                Id = "pagsubok_3",
                Prompt = "[TEST CONTENT] Salawikain ng Alonawon: Kumpletuhin ang kasabihan: 'Ang hindi marunong lumingon sa pinanggalingan...'",
                SampleAnswer = "ay hindi makakarating sa paroroonan",
                TimeLimitSec = 30,
                IsTestContentPlaceholder = true,
            },
            new PagsubokCard
            {
                Id = "pagsubok_4",
                Prompt = "[TEST CONTENT] Pagsubok ng Himaraya: Sa mitolohiyang Pilipino, anong ibon ang may mahiwagang awit na nagpapagaling ng karamdaman at nagpapatulog?",
                SampleAnswer = "Ibong Adarna",
                TimeLimitSec = 45,
                IsTestContentPlaceholder = true,
            },
            new PagsubokCard
            {
                Id = "pagsubok_5",
                Prompt = "[TEST CONTENT] Bugtong ng Diwa: 'Isang prinsesa, nakaupo sa tasa.' Ano ito?",
                SampleAnswer = "Kasoy",
                TimeLimitSec = 30,
                IsTestContentPlaceholder = true,
            },
            new PagsubokCard
            {
                Id = "pagsubok_6",
                Prompt = "[TEST CONTENT] Pagsubok ng Katapangan: Bakit nagsasabi ng 'Tabi-tabi po' ang mga naglalakbay sa kagubatan?",
                SampleAnswer = "Paggalang sa mga Nuno o Duwende",
                TimeLimitSec = 30,
                IsTestContentPlaceholder = true,
            },
        };

        /// <summary>
        /// Huling Hamon Final Gate Cards.
        /// Timed individual cards for Aetherya final gate.
        /// Labeled visibly with [TEST CONTENT] per GDD Rule 0.2 & 15.6.
        /// </summary>
        public static readonly IReadOnlyList<HulingHamonCard> HulingHamonCards = new List<HulingHamonCard>
        {
            new HulingHamonCard
            {
                Id = "huling_hamon_1",
                Prompt = "[TEST CONTENT] Huling Hamon ng Diwa: 'Ano ang liwanag na hindi nagmumula sa araw o apoy, kundi sa pagkakaisa at katotohanan ng mga manlalakbay?'",
                SampleAnswer = "Diwa",
                TimeLimitSec = 60,
                IsTestContentPlaceholder = true,
            },
            new HulingHamonCard
            {
                Id = "huling_hamon_2",
                Prompt = "[TEST CONTENT] Huling Pagsubok sa Aetherya: 'Pangalanan ang apat na sinaunang elemento na binagtas upang marating ang sanktwaryong ito.'",
                SampleAnswer = "Lupa, Apoy, Tubig, Hangin (Talvaris, Liyabarya, Alonawon, Himaraya)",
                TimeLimitSec = 60,
                IsTestContentPlaceholder = true,
            },
            new HulingHamonCard
            {
                Id = "huling_hamon_3",
                Prompt = "[TEST CONTENT] Pag-angat ng Diwa: 'Ano ang pinagmulan ng sumpang lumulukob sa baybayin kapag ang Bakunawa ay humalik sa buwan?'",
                SampleAnswer = "Eklipse / Karimlan ng Gabi",
                TimeLimitSec = 60,
                IsTestContentPlaceholder = true,
            },
        };

        /// <summary>
        /// Creates a fresh HostOptions instance matching DEFAULT_HOST_OPTIONS in src/game/gameEngine.ts.
        /// </summary>
        public static HostOptions CreateDefaultHostOptions()
        {
            var kapalaransEnabled = new Dictionary<int, bool>(KapalaranCards.Count);
            foreach (var card in KapalaranCards)
            {
                kapalaransEnabled[card.Id] = !(card.IsDisabled ?? false);
            }

            var biyayasEnabled = new Dictionary<BiyayaCardId, bool>
            {
                [BiyayaCardId.ISA_PA] = true,
                [BiyayaCardId.SANGGA] = true,
                [BiyayaCardId.LAKTAW] = true,
                [BiyayaCardId.BALIKTAD] = true,
                [BiyayaCardId.PALIT_ANYO] = true,
                [BiyayaCardId.DAGDAG_HAKBANG] = true,
                [BiyayaCardId.HATAK] = true,
            };

            var pahiwatigsEnabled = new Dictionary<int, bool>(PahiwatigCards.Count);
            foreach (var card in PahiwatigCards)
            {
                pahiwatigsEnabled[card.Id] = true;
            }

            return new HostOptions
            {
                ClockLengthMinutes = 30,
                PahiwatigTimerSeconds = 45,
                PagsubokTimerSeconds = 30,
                HulingHamonTimerSeconds = 60,
                SanggaReactionTimerSeconds = 15,
                CardsPerTurnLimit = 1,
                LockHuliUntilFirstGate = false,
                WrongHuliRevealsRole = false,
                ChainedTriggerLimit = 2,
                KapalaransEnabled = kapalaransEnabled,
                BiyayasEnabled = biyayasEnabled,
                PahiwatigsEnabled = pahiwatigsEnabled,
                AutoBotTurns = false,
            };
        }

        public static KapalaranCard GetKapalaranById(int id)
        {
            for (int i = 0; i < KapalaranCards.Count; i++)
            {
                if (KapalaranCards[i].Id == id) return KapalaranCards[i];
            }
            return null;
        }

        public static BiyayaCard GetBiyaya(BiyayaCardId id)
        {
            return BiyayaCards.TryGetValue(id, out var card) ? card : null;
        }

        public static SumpaCard GetSumpa(SumpaIdentity identity)
        {
            for (int i = 0; i < SumpaCards.Count; i++)
            {
                if (SumpaCards[i].Identity == identity) return SumpaCards[i];
            }
            return null;
        }

        public static PahiwatigCard GetPahiwatigById(int id)
        {
            for (int i = 0; i < PahiwatigCards.Count; i++)
            {
                if (PahiwatigCards[i].Id == id) return PahiwatigCards[i];
            }
            return null;
        }

        public static PagsubokCard GetPagsubokById(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < PagsubokCards.Count; i++)
            {
                if (string.Equals(PagsubokCards[i].Id, id, StringComparison.Ordinal)) return PagsubokCards[i];
            }
            return null;
        }

        public static HulingHamonCard GetHulingHamonById(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < HulingHamonCards.Count; i++)
            {
                if (string.Equals(HulingHamonCards[i].Id, id, StringComparison.Ordinal)) return HulingHamonCards[i];
            }
            return null;
        }
    }
}
