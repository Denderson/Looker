using BepInEx;
using BepInEx.Logging;
using Looker.CWTs;
using Menu.Remix.MixedUI;
using Mono.Cecil.Cil;
using MonoMod.Cil;
using MonoMod.RuntimeDetour;
using MoreSlugcats;
using Music;
using RWCustom;
using SlugBase;
using SlugBase.Features;
using System;
using System.Collections.Generic;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime;
using System.Runtime.CompilerServices;
using System.Runtime.Remoting.Contexts;
using System.Security.Cryptography;
using System.Security.Permissions;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Playables;
using Watcher;
using static Looker.Plugin;
using static SlugBase.Features.FeatureTypes;

namespace Looker.Regions
{
    public static class LMisc
    {
        // How much the player is pushed back toward the camera area
        private const float oobPushStrength = 10f;

        // How far outside the camera bounds before push kicks in
        private const float oobMargin = 0f;

        // How far into the camera bounds is the Player pushed
        private const float oobInnerMargin = 20f;

        // How long does player need to be out of bounds before the push (if set to zero, weird stuff when going through screens)
        public const int oobRequirement = 10;


        public static void Player_Update(On.Player.orig_Update orig, Player self, bool eu)
        {
            orig(self, eu);

            if (self?.room == null) return;
            if (!PlayerCWT.TryGetData(self, out var data)) return;

            if (CheckMechanics(self.room, "storage", "WARD"))
            {
                RoomCamera camera = FindCameraForRoom(self.room);
                if (camera == null)
                {
                    return;
                }

                Vector2 cameraPos = camera.pos;

                float camWidth = camera.sSize.x;
                float camHeight = camera.sSize.y;

                float left = cameraPos.x - oobMargin + 20;
                float right = cameraPos.x + camWidth + oobMargin - 20;
                float bottom = cameraPos.y - oobMargin;
                float top = cameraPos.y + camHeight + oobMargin;

                Vector2 playerPos = self.mainBodyChunk.pos;
                Vector2 pushDir = Vector2.zero;

                // Check horizontal OOB
                if (playerPos.x < left)
                {
                    pushDir.x = cameraPos.x + oobInnerMargin - playerPos.x;
                }
                else if (playerPos.x > right)
                {
                    pushDir.x = (cameraPos.x + camWidth - oobInnerMargin) - playerPos.x;
                }

                // Check vertical OOB
                if (playerPos.y < bottom && self.gravity == 0f)
                {
                    pushDir.y = cameraPos.y + oobInnerMargin - playerPos.y;
                }
                else if (playerPos.y > top)
                {
                    pushDir.y = (cameraPos.y + camHeight - oobInnerMargin) - playerPos.y;
                }

                // Check if any collision happened, dont run code afterwards if not
                if (pushDir == Vector2.zero)
                {
                    data.oobTimer = 0;
                    return;
                }

                if (data.oobTimer < oobRequirement)
                {
                    data.oobTimer++;
                    return;
                }
                data.oobTimer = 0;

                if (!OptionsMenu.nonLethalBorders.Value && !CheckEasyMode(self.room) && self.gravity == 0)
                {
                    self.Die();
                    self.room.AddObject(new ZapCoil.ZapFlash(self.firstChunk.pos, 2f));
                    self.room.PlaySound(SoundID.Zapper_Zap, self.firstChunk.pos, 1f, 1f);
                }

                Vector2 force = pushDir.normalized * oobPushStrength;
                foreach (BodyChunk chunk in self.bodyChunks)
                {
                    chunk.vel += force;
                }
            }

            if (CheckMechanics(self.room, "stormy", "WSKC"))
            {
                Color lightningColor = new Color(0.7f, 0.7f, 1f); // TODO make it dynamic
                if (data.evilLightningWarning)
                {
                    if (UnityEngine.Random.value < 0.04f && self.bodyChunks.Length > 0)
                    {
                        int chunkIndex = UnityEngine.Random.Range(0, self.bodyChunks.Length);
                        BodyChunk chunk = self.bodyChunks[chunkIndex];
                        self.room.AddObject(new Spark(chunk.pos + Custom.RNV() * chunk.rad, Custom.RNV() * 3f, lightningColor, null, 6, 14));
                    }
                }
                if (data.evilLightningSparks > 0)
                {
                    data.evilLightningSparks--;
                    float urgency = 1f - Mathf.Clamp01((float)data.evilLightningSparks / (float)Mathf.Max(1, self.eyesClosedTime));
                    float chance = Mathf.Lerp(0.08f, 0.6f, urgency);

                    if (UnityEngine.Random.value < chance && self.bodyChunks.Length > 0)
                    {
                        int sparkCount = 1 + (int)(urgency * 2f);
                        for (int i = 0; i < sparkCount; i++)
                        {
                            int chunkIndex = UnityEngine.Random.Range(0, self.bodyChunks.Length);
                            BodyChunk chunk = self.bodyChunks[chunkIndex];
                            self.room.AddObject(new Spark(chunk.pos + Custom.RNV() * chunk.rad, Custom.RNV() * Mathf.Lerp(4f, 12f, urgency), Color.Lerp(lightningColor, Color.white, urgency), null, 8, 20));
                        }
                    }
                }
            }
        }

        private static RoomCamera FindCameraForRoom(Room room)
        {
            if (room?.game == null) return null;

            foreach (RoomCamera cam in room.game.cameras)
            {
                if (cam.room == room)
                {
                    return cam;
                }
            }
            return null;
        }

        public static void Lizard_ctor(On.Lizard.orig_ctor orig, Lizard self, AbstractCreature abstractCreature, World world)
        {
            if (world?.game?.StoryCharacter != LookerEnums.looker)
            {
                orig(self, abstractCreature, world);
                return;
            }
            if (world.game.GetStorySession.saveState.GetBool(SaveFileCode.reachedThrone))
            {
                if (self?.LizardState != null)
                {
                    float randomValue = UnityEngine.Random.value;
                    if (randomValue > 0.95f)
                    {
                        self.LizardState.rotType = LizardState.RotType.Full;
                    }
                    else if (randomValue > 0.85f)
                    {
                        self.LizardState.rotType = LizardState.RotType.Opossum;
                    }
                    else if (randomValue > 0.70f)
                    {
                        self.LizardState.rotType = LizardState.RotType.Slight;
                    }
                }
            }

            orig(self, abstractCreature, world);
            if (world?.region?.name != null)
            {
                string regionName = world.region.name.ToLowerInvariant();
                if (regionName.Contains("wvwa"))
                {
                    self.effectColor = Custom.HSL2RGB(Custom.WrappedRandomVariation(0.87f, 0.1f, 0.6f), 1f, Custom.ClampedRandomVariation(0.5f, 0.15f, 0.1f));
                }
                if (regionName.Contains("warg") && (OptionsMenu.strongerLizardChance.Value == 1f || UnityEngine.Random.value < OptionsMenu.strongerLizardChance.Value))
                {
                    if ((OptionsMenu.lizardsCanLeap.Value || CheckEasyMode(self.room)) && self.jumpModule == null) self.jumpModule = new LizardJumpModule(self);
                    if (OptionsMenu.lizardsCanShield.Value && self.blizzardModule == null) self.blizzardModule = new LizardBlizzardModule(self);
                }
            }

            if (self.spawnDataEvil == 0)
            {
                self.spawnDataEvil = 0.3f * OptionsMenu.spawnFileDifficulty.Value;
            }
        }
        public static float LikeOfPlayer(On.CreatureCommunities.orig_LikeOfPlayer orig, CreatureCommunities self, CreatureCommunities.CommunityID commID, int region, int playerNumber)
        {
            if (self.session is StoryGameSession)
            {
                playerNumber = 0;
                if (commID == WatcherEnums.CommunityID.BoxWorms && (self.session as StoryGameSession).saveStateNumber == LookerEnums.looker)
                {
                    return -1f;
                }
            }
            return orig(self, commID, region, playerNumber);
        }
        public static void BrokenAntiGravity_Update(On.AntiGravity.BrokenAntiGravity.orig_Update orig, AntiGravity.BrokenAntiGravity self)
        {
            orig(self);
            if (CheckMechanics(self.game, "storage", "WARD") && OptionsMenu.normalGravity.Value)
            {
                self.counter = 10;
                self.progress = 0f;
                self.from = 0f;
                self.to = 0f;
            }
        }

        public static void Inspector_InitiateGraphicsModule(On.MoreSlugcats.Inspector.orig_InitiateGraphicsModule orig, Inspector self)
        {
            if (self.ownerIterator == -1)
            {
                if (CheckMechanics(self.room, "storage", "WARD")) { self.ownerIterator = 752; }
            }
            orig(self);
        }

        public static Color On_Inspector_get_OwneriteratorColor(Func<Inspector, Color> orig, Inspector self)
        {
            if (self.ownerIterator == 752) { return new Color(0.59f, 0.38f, 1f); }
            return orig(self);
        }



        public static int RainCycle_GetDesiredCycleLength(On.RainCycle.orig_GetDesiredCycleLength orig, RainCycle self)
        {
            int value = orig(self);

            if (self?.world?.game?.StoryCharacter != null)
            {
                if (self.world.game.StoryCharacter == LookerEnums.looker)
                {
                    if (self?.world?.region?.name != null && self.world.region.name == "WSKA")
                    {
                        value = (int)((float)value * (0.35 * OptionsMenu.rainTimerMult.Value));
                    }
                    else if (self?.world?.region?.name != null && self.world.region.name == "WRRA")
                    {
                        value = (int)((float)value * 0.50);
                    }
                }
            }
            else
            {
                Log.LogMessage("Couldnt find story character for rain cycle!");
            }
            return value;
        }

        public static void Player_LungUpdate(On.Player.orig_LungUpdate orig, Player self)
        {
            orig(self);
            if (!CWTs.PlayerCWT.TryGetData(self, out var data)) return;
            if (self.room != null && CheckMechanics(self.room, "salination", "WARB") && self.airInLungs <= 0.1f && OptionsMenu.emergencyBreath.Value && !data.usedEmergencyBreath)
            {
                data.usedEmergencyBreath = true;
                for (int i = 0; i < 10; i++)
                {
                    Bubble bubble = new(self.firstChunk.pos + Custom.RNV() * UnityEngine.Random.value * 6f, Custom.RNV() * 1.5f * Mathf.Lerp(6f, 16f, UnityEngine.Random.value) * Mathf.InverseLerp(0f, 0.45f, 0.5f), bottomBubble: false, fakeWaterBubble: false);
                    self.room.AddObject(bubble);
                    bubble.age = 600 - UnityEngine.Random.Range(20, UnityEngine.Random.Range(30, 80));
                }
                self.airInLungs = 1f;
                self.lungsExhausted = false;
            }
        }

        public static int LethalThunderStorm_GetLethalDelay(On.Watcher.LethalThunderStorm.orig_GetLethalDelay orig, LethalThunderStorm self, float amount)
        {
            int value = orig(self, amount);
            if (self?.room != null && CheckMechanics(self.room, "stormy", "WSKC"))
            {
                if (CheckEasyMode(self.room)) { return (int)(value / Math.Min(OptionsMenu.lightningSpawnSpeed.Value, 0.7f)); }
                else { return (int)(value / OptionsMenu.lightningSpawnSpeed.Value); }
            }
            return value;
        }

        public static Vector2 StaticBuildup_GetBestTarget(On.Watcher.LightningMaker.StaticBuildup.orig_GetBestTarget orig, LightningMaker.StaticBuildup self)
        {
            Vector2 value = orig(self);
            if (OptionsMenu.lessEvilLightnings.Value || CheckEasyMode(self.room)) return value;
            if (!CheckMechanics(self?.room, "stormy", "WSKC")) return value;
            if (self.room.lightningMaker == null) return value;

            IntVector2 buildupTile = self.room.GetTilePosition(self.pos);
            foreach (PhysicalObject physicalObject in self.targets)
            {
                if (physicalObject != null && !self.IsTargetForbidden(physicalObject) && !self.room.lightningMaker.IsPosProtected(physicalObject.firstChunk.pos) && physicalObject is Player player && PlayerCWT.TryGetData(player, out var data))
                {
                    IntVector2 targetTile = self.room.GetTilePosition(physicalObject.firstChunk.pos);
                    if (!self.room.RayTraceTilesForTerrain(buildupTile.x, buildupTile.y, targetTile.x, targetTile.y))
                    {
                        continue;
                    }

                    if (data.timesUntilTargetedByLightning > 0)
                    {
                        data.timesUntilTargetedByLightning--;
                        if (data.timesUntilTargetedByLightning == 0)
                        {
                            data.evilLightningWarning = true;
                        }
                        return value;
                    }
                    data.timesUntilTargetedByLightning = 3;
                    return physicalObject.firstChunk.pos;
                }
            }
            return value;
        }

        public static void LightningMaker_Strike(On.Watcher.LightningMaker.orig_Strike orig, LightningMaker self, Vector2 pos, float branchingChance, float size, float effectRadius, float killRadius, int delayFrames)
        {
            if (self?.room?.abstractRoom != null && (!self.IsPosProtected(pos) || killRadius == 0f))
            {
                foreach (AbstractCreature ac in self.room.abstractRoom.creatures)
                {
                    if (ac?.realizedCreature is Player player && PlayerCWT.TryGetData(player, out var data) && data.evilLightningWarning)
                    {
                        data.evilLightningWarning = false;
                        int totalDelay = delayFrames + 4;
                        player.eyesClosedTime = totalDelay;
                        data.evilLightningSparks = totalDelay;
                    }
                }
            }
            orig(self, pos, branchingChance, size, effectRadius, killRadius, delayFrames);
        }

        public static void Player_AddFood(On.Player.orig_AddFood orig, Player self, int add)
        {
            orig(self, add);
            if (Plugin.CheckMechanics(self.room, "wrecks", "WRRA"))
            {
                self.InjectPoison(OptionsMenu.halvedPoison.Value ? 0.10f : 0.20f, new Color(0.8f, 0f, 0f));
            }
        }

        public static void Frog_Attach(On.Watcher.Frog.orig_Attach orig, Frog self, BodyChunk chunk, bool suckFood)
        {
            if (Plugin.CheckMechanics(self.room, "wrecks", "WRRA") && (!OptionsMenu.noFrogStacking.Value || !CheckEasyMode(self.room)) && chunk.owner is Creature && (chunk.owner as Creature).grabbedBy.Count > 0)
            {
                foreach (Creature.Grasp grasp in (chunk.owner as Creature).grabbedBy)
                {
                    if (grasp.grabber is Frog)
                    {
                        var room = self.room;
                        var pos = self.mainBodyChunk.pos;
                        var color = self.ShortCutColor();
                        room.AddObject(new Explosion(room, self, pos, 7, 250f, 6.2f, 2f, 280f, 0.25f, self, 0.7f, 160f, 1f));
                        room.AddObject(new Explosion.ExplosionLight(pos, 280f, 1f, 7, color));
                        room.AddObject(new Explosion.ExplosionLight(pos, 230f, 1f, 3, new Color(1f, 1f, 1f)));
                        room.AddObject(new ExplosionSpikes(room, pos, 14, 30f, 9f, 7f, 170f, color));
                        room.ScreenMovement(pos, default, 1.3f);
                        orig(self, chunk, suckFood);
                        return;
                    }
                }
            }
            orig(self, chunk, suckFood);
        }

        public static void StrikeAOE_ctor(On.Watcher.LightningMaker.StrikeAOE.orig_ctor orig, LightningMaker.StrikeAOE self, Vector2 pos, float effectRadius, float killRadius, PhysicalObject[] targets, Room room, Color col)
        {
            if (room.game.StoryCharacter == LookerEnums.looker && !OptionsMenu.smallerLightnings.Value)
            {
                orig(self, pos, effectRadius * 2, killRadius * 2, targets, room, col);
                return;
            }
            orig(self, pos, effectRadius, killRadius, targets, room, col);
        }

        public static void Angler_Update(On.Watcher.Angler.orig_Update orig, Angler self, bool eu)
        {
            orig(self, eu);
            if (CheckMechanics(self?.room, "salination", "WARB"))
            {
                if (self?.lightSource?.pos != null && self.Submersion > 0.9f)
                {
                    Bubble bubble = new(self.lightSource.pos + Custom.RNV() * UnityEngine.Random.value * 6f, Custom.RNV() * 1.5f * Mathf.Lerp(6f, 16f, UnityEngine.Random.value) * Mathf.InverseLerp(0f, 0.45f, 0.5f), bottomBubble: false, fakeWaterBubble: false);
                    self.room.AddObject(bubble);
                    bubble.age = 600 - UnityEngine.Random.Range(20, UnityEngine.Random.Range(30, 80));
                    for (int i = 0; i < self.room.abstractRoom.creatures.Count; i++)
                    {
                        if (self.room.abstractRoom.creatures[i].rippleLayer != 0)
                        {
                            continue;
                        }
                        if (self.room.abstractRoom.creatures[i].realizedCreature is Player && (!CheckEasyMode(self.room) && Custom.DistLess(self.lightSource.pos, self.room.abstractRoom.creatures[i].realizedCreature.mainBodyChunk.pos, 130f * OptionsMenu.breathZoneSize.Value) || (CheckEasyMode(self.room) && Custom.DistLess(self.lightSource.pos, self.room.abstractRoom.creatures[i].realizedCreature.mainBodyChunk.pos, 130f * Math.Max(OptionsMenu.breathZoneSize.Value, 1.5f)))))
                        {
                            (self.room.abstractRoom.creatures[i].realizedCreature as Player).airInLungs = 1f;
                        }
                    }
                }
            }
        }

        public static void Creature_Update(ILContext il)
        {
            FieldInfo waterIsLethal = typeof(Water).GetField(nameof(Water.WaterIsLethal));

            if (waterIsLethal == null)
            {
                Log.LogMessage("WaterIsLethal field not found!");
                return;
            }

            ILCursor c = new(il);

            if (!c.TryGotoNext(MoveType.After, x => x.MatchLdfld(waterIsLethal)))
            {
                Log.LogMessage("Creature_Update IL ldfld failed!");
                return;
            }

            c.Emit(OpCodes.Ldarg_0);
            c.EmitDelegate<Func<Creature, bool>>(IsWaterNonlethal);
            c.Emit(OpCodes.Not);
            c.Emit(OpCodes.And);
        }

        public static bool IsWaterNonlethal(Creature creature)
        {
            if (CheckMechanics(creature?.room, "waterways", "WVWA") && (CheckEasyMode(creature.room) || OptionsMenu.acidProtection.Value) && creature is Player player && PlayerCWT.TryGetData(player, out var data) && data.acidShieldTimer > 0)
            {
                return true;
            }
            return false;
        }

        public static void HazerGraphics_ctor(On.HazerGraphics.orig_ctor orig, HazerGraphics self, PhysicalObject ow)
        {
            orig(self, ow);
            if (CheckMechanics(self.owner.room, "waterways", "WVWA"))
            {
                self.skinColor = new HSLColor(0.75f + Mathf.Lerp(-0.03f, 0.03f, UnityEngine.Random.value), 0.6f + UnityEngine.Random.value * 0.1f, 0.7f + UnityEngine.Random.value * 0.1f);
                self.secondColor = new HSLColor(self.skinColor.hue + Mathf.Lerp(-0.1f, 0.1f, UnityEngine.Random.value), Mathf.Lerp(self.skinColor.saturation, 1f, UnityEngine.Random.value), self.skinColor.lightness - UnityEngine.Random.value * 0.4f);
            }

        }
        public static void Player_checkInput(On.Player.orig_checkInput orig, Player self)
        {
            if (!CWTs.PlayerCWT.TryGetData(self, out var data))
            {
                orig(self); 
                return;
            }
            if (self?.SlugCatClass == LookerEnums.looker && data.fakingDeath > 0)
            {
                self.stun = 0;
                orig(self);
                self.stun = 15;
                self.input[0].x = 0;
                self.input[0].analogueDir *= 0f;
                self.input[0].jmp = false;
                self.input[0].thrw = false;
                self.input[0].pckp = false;
            }
            else orig(self);

            if (Plugin.CheckMechanics(self.room, "fetid", "WARC") && self.mushroomEffect <= 0)
            {
                if (data.reverseHorizontal)
                {
                    self.input[0].x *= -1;
                    self.input[0].analogueDir.x *= -1;
                }
                if (data.reverseVertical)
                {
                    self.input[0].y *= -1;
                    self.input[0].analogueDir.y *= -1;
                }
                switch (data.controlOffset % 3)
                {
                    case 0:
                        {
                            (self.input[0].thrw, self.input[0].pckp) = (self.input[0].pckp, self.input[0].thrw);
                            break;
                        }
                    case 1:
                        {
                            (self.input[0].jmp, self.input[0].pckp) = (self.input[0].pckp, self.input[0].jmp);
                            break;
                        }
                    case 2:
                        {
                            (self.input[0].jmp, self.input[0].thrw) = (self.input[0].thrw, self.input[0].jmp);
                            break;
                        }
                }
            }
        }
        /*public static Color BoxWormGraphics_BaseColor_Room(On.Watcher.BoxWormGraphics.orig_BaseColor_Room orig, Room room)
        {
            if (room.game.IsStorySession && room.world.game.GetStorySession.characterStats.name == LookerEnums.looker && room.world.name == "WTDA")
            {
                return BoxWormColor;
            }
            return orig(room);
        }

        public static Color BoxWormGraphics_BaseColor_AbstractRoom(On.Watcher.BoxWormGraphics.orig_BaseColor_AbstractRoom orig, AbstractRoom room)
        {
            if (room.world.game.IsStorySession && room.world.game.GetStorySession.characterStats.name == LookerEnums.looker && room.world.name == "WTDA")
            {
                return BoxWormColor;
            }
            return orig(room);
        }*/
        public static void MoreSlugcats_MoonCloak_InitiateSprites(On.MoreSlugcats.MoonCloak.orig_InitiateSprites orig, MoreSlugcats.MoonCloak self, RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam)
        {
            if (self.room.world.game.IsStorySession && self.room.world.game.GetStorySession.characterStats.name == LookerEnums.looker)
            {
                sLeaser.sprites = new FSprite[1];
                if (self.room.roomSettings.DangerType == DLCSharedEnums.RoomRainDangerType.Blizzard || self.room.roomSettings.DangerType == RoomRain.DangerType.AerieBlizzard || self.room.world.name == "WSKB" || (Region.IsSentientRotRegion(self.room.world.name) && self.room.abstractRoom.name != "WSSR_AI")) sLeaser.sprites[0] = TriangleMesh.MakeGridMesh("MoonCloakTex", self.divs - 1); //broken cloak
                else sLeaser.sprites[0] = TriangleMesh.MakeGridMesh("Futile_White", self.divs - 1); //normal cloak
                for (int i = 0; i < self.divs; i++)
                {
                    for (int j = 0; j < self.divs; j++)
                    {
                        (sLeaser.sprites[0] as TriangleMesh).verticeColors[j * self.divs + i] = self.Color((float)i / (float)(self.divs - 1));
                    }
                }
                self.AddToContainer(sLeaser, rCam, null);
            }
            else orig(self, sLeaser, rCam);
        }
        public static Color MoreSlugcats_MoonCloak_Color(On.MoreSlugcats.MoonCloak.orig_Color orig, MoonCloak self, float f)
        {
            if (self.room.world.game.IsStorySession && self.room.world.game.GetStorySession.characterStats.name == LookerEnums.looker)
            {
                if (self.room.roomSettings.DangerType == DLCSharedEnums.RoomRainDangerType.Blizzard || self.room.roomSettings.DangerType == RoomRain.DangerType.AerieBlizzard)
                {
                    return Color.Lerp(Custom.HSL2RGB(Mathf.Lerp(0.08f, 0.02f, Mathf.Pow(f, 2f)), Mathf.Lerp(1f, 0.8f, f), 0.5f), Color.white, 0.3f); //CL pebbles
                }
                if ((Region.HasSentientRotResistance(self.room.world.name) && !Region.IsSentientRotRegion(self.room.world.name)) || self.room.abstractRoom.name == "WSSR_AI")
                {
                    return Custom.HSL2RGB(Mathf.Lerp(0f, 0.2f, f), Mathf.Lerp(0.5f, 1f, f), Mathf.Lerp(0.4f, 0.75f, f)); //sliver
                }
                if (self.room.world.name == "WSKB")
                {
                    return Custom.HSL2RGB(Mathf.Lerp(0.38f, 0.32f, Mathf.Pow(f, 2f)), Mathf.Lerp(0f, 0.1f, Mathf.Pow(f, 1.1f)), Mathf.Lerp(0.7f, 0.3f, Mathf.Pow(f, 6f))); //white
                }
                if (Region.IsSentientRotRegion(self.room.world.name))
                {
                    return Custom.HSL2RGB(0.73f, Mathf.Lerp(0f, 0.77f, Mathf.Pow(f, 1.1f)), Mathf.Lerp(0.01f, 0.47f, Mathf.Pow(f, 6f))); //white
                }
                return Custom.HSL2RGB(Mathf.Lerp(0.08f, 0.02f, Mathf.Pow(f, 2f)), Mathf.Lerp(1f, 0.8f, f), 0.5f); //pebbles
                //return Custom.HSL2RGB(Mathf.Lerp(0.08f, 0.02f, Mathf.Pow(f, 2f)), Mathf.Lerp(0.6f, 0.4f, f), 0.4f); //other
            }
            else return orig(self, f);
        }
        public static void PlayerGraphics_Gown_InitiateSprite(On.PlayerGraphics.Gown.orig_InitiateSprite orig, PlayerGraphics.Gown self, int sprite, RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam)
        {
            if (self.owner.player.room.world.game.IsStorySession && self.owner.player.room.world.game.GetStorySession.characterStats.name == LookerEnums.looker)
            {
                if (self.owner.player.room.roomSettings.DangerType == DLCSharedEnums.RoomRainDangerType.Blizzard || self.owner.player.room.roomSettings.DangerType == RoomRain.DangerType.AerieBlizzard || self.owner.player.room.world.name == "WSKB" || (Region.IsSentientRotRegion(self.owner.player.room.world.name) && self.owner.player.room.abstractRoom.name != "WSSR_AI")) sLeaser.sprites[sprite] = TriangleMesh.MakeGridMesh("MoonCloakTex", self.divs - 1); //broken cloak
                else sLeaser.sprites[sprite] = TriangleMesh.MakeGridMesh("Futile_White", self.divs - 1); //normal cloak
                for (int i = 0; i < self.divs; i++)
                {
                    for (int j = 0; j < self.divs; j++)
                    {
                        self.clothPoints[i, j, 0] = self.owner.player.firstChunk.pos;
                        self.clothPoints[i, j, 1] = self.owner.player.firstChunk.pos;
                        self.clothPoints[i, j, 2] = new Vector2(0f, 0f);
                    }
                }
            }
            else orig(self, sprite, sLeaser, rCam);
        }
        public static Color PlayerGraphics_Gown_Color(On.PlayerGraphics.Gown.orig_Color orig, PlayerGraphics.Gown self, float f)
        {
            if (self.owner.player.room.world.game.IsStorySession && self.owner.player.room.world.game.GetStorySession.characterStats.name == LookerEnums.looker)
            {
                if (self.owner.player.room.roomSettings.DangerType == DLCSharedEnums.RoomRainDangerType.Blizzard || self.owner.player.room.roomSettings.DangerType == RoomRain.DangerType.AerieBlizzard)
                {
                    return Color.Lerp(Custom.HSL2RGB(Mathf.Lerp(0.08f, 0.02f, Mathf.Pow(f, 2f)), Mathf.Lerp(1f, 0.8f, f), 0.5f), Color.white, 0.3f); //CL pebbles
                }
                if ((Region.HasSentientRotResistance(self.owner.player.room.world.name) && !Region.IsSentientRotRegion(self.owner.player.room.world.name)) || self.owner.player.room.abstractRoom.name == "WSSR_AI")
                {
                    return Custom.HSL2RGB(Mathf.Lerp(0f, 0.2f, f), Mathf.Lerp(0.5f, 1f, f), Mathf.Lerp(0.4f, 0.75f, f)); //sliver
                }
                if (self.owner.player.room.world.name == "WSKB")
                {
                    return Custom.HSL2RGB(Mathf.Lerp(0.38f, 0.32f, Mathf.Pow(f, 2f)), Mathf.Lerp(0f, 0.1f, Mathf.Pow(f, 1.1f)), Mathf.Lerp(0.7f, 0.3f, Mathf.Pow(f, 6f))); //white
                }
                if (Region.IsSentientRotRegion(self.owner.player.room.world.name))
                {
                    return Custom.HSL2RGB(0.73f, Mathf.Lerp(0f, 0.77f, Mathf.Pow(f, 1.1f)), Mathf.Lerp(0.01f, 0.47f, Mathf.Pow(f, 6f))); //rot
                }
                return Custom.HSL2RGB(Mathf.Lerp(0.08f, 0.02f, Mathf.Pow(f, 2f)), Mathf.Lerp(1f, 0.8f, f), 0.5f); //pebbles
                //return Custom.HSL2RGB(Mathf.Lerp(0.08f, 0.02f, Mathf.Pow(f, 2f)), Mathf.Lerp(0.6f, 0.4f, f), 0.4f); //other
            }
            else return orig(self, f);
        }

        public static void RainCycle_Update(On.RainCycle.orig_Update orig, RainCycle self)
        {
            orig(self);
            if (self?.world?.game?.StoryCharacter == LookerEnums.looker)
            {
                if (self.world.region.name == "WRRA")
                {
                    if (self.TimeUntilRain <= 200)
                    {
                        self.timer--;
                    }
                }
                if (self.world.region.name == "WARA")
                {
                    if (self.TimeUntilRain <= 600)
                    {
                        self.timer--;
                    }
                }
            }
        }

        public static bool DaddyCorruption_SentientRotMode(On.DaddyCorruption.orig_SentientRotMode orig, Room rm)
        {
            return orig(rm) || (rm.world?.game?.StoryCharacter == LookerEnums.looker);
        }

        public static string SaveState_SaveToString(On.SaveState.orig_SaveToString orig, SaveState self)
        {
            if (self.saveStateNumber == LookerEnums.looker)
            {
                self.respawnCreatures = [];
                self.waitRespawnCreatures = [];
            }
            return orig(self);
        }

        public static void WorldLoader_GeneratePopulation(On.WorldLoader.orig_GeneratePopulation orig, WorldLoader self, bool fresh)
        {
            if (self?.game?.StoryCharacter == LookerEnums.looker)
            {
                foreach (AbstractRoom abstractRoom in self.abstractRooms)
                {
                    if (!abstractRoom.shelter)
                    {
                        abstractRoom.creatures.Clear();
                        abstractRoom.entitiesInDens.Clear();
                        continue;
                    }
                    for (int num3 = abstractRoom.creatures.Count - 1; num3 >= 0; num3--)
                    {
                        if (!AbstractPhysicalObject.IsObjectImportant(abstractRoom.creatures[num3], self.world))
                        {
                            abstractRoom.creatures.RemoveAt(num3);
                        }
                    }
                    abstractRoom.entitiesInDens.Clear();
                }
                orig(self, true);
                return;
            }
            orig(self, fresh);
        }

        public static void SingularityBomb_ctor(On.MoreSlugcats.SingularityBomb.orig_ctor orig, SingularityBomb self, AbstractPhysicalObject abstractPhysicalObject, World world)
        {
            if (world?.game?.StoryCharacter == LookerEnums.looker)
            {
                self.zeroMode = true;
            }
            orig(self, abstractPhysicalObject, world);
        }

        public static void Room_Loaded(On.Room.orig_Loaded orig, Room self)
        {
            if (self?.game?.StoryCharacter != LookerEnums.looker)
            {
                orig(self);
                return;
            }

            if (self.abstractRoom.firstTimeRealized)
            {
                Log.LogMessage("First time realised!");
                for (int i = 0; i < self.roomSettings.placedObjects.Count; i++)
                {
                    if (self.roomSettings.placedObjects[i].type == WatcherEnums.PlacedObjectType.WeaverSpot && self.roomSettings.placedObjects[i].active)
                    {
                        Vector2 spawnPosition = self.roomSettings.placedObjects[i].pos;
                        Log.LogMessage("Let's go gambling!");
                        if ((RXRandom.Int(100) < (int)(SaveFileCode.LinkCount(self.game.GetStorySession.saveState) / 5) * 15 * (0.5f + (0.25f * OptionsMenu.spawnFileDifficulty.Value))) && SaveFileCode.LinkCount(self.game.GetStorySession.saveState) >= 5)
                        {
                            AbstractCreature abstractCreature = new(self.world, StaticWorld.GetCreatureTemplate(lsfUtils.Enums.CreatureTemplateType.WeaverLizard), null, self.GetWorldCoordinate(spawnPosition), self.game.GetNewID());
                            self.abstractRoom.AddEntity(abstractCreature);
                            abstractCreature.RealizeInRoom();
                            self.AddObject(new ShockWave(spawnPosition, 400f, 0.25f, 15, false));
                            self.PlaySound(WatcherEnums.WatcherSoundID.Templar_Shield_Explode);
                            Log.LogMessage("I can't stop winning!");
                        }
                        else Log.LogMessage("Aw dangit.");
                    }
                }
            }

            orig(self);

            for (int i = 0; i < self.roomSettings.placedObjects.Count; i++)
            {
                if (self.roomSettings.placedObjects[i].type == WatcherEnums.PlacedObjectType.SpinningTopSpot)
                {
                    SpinningTop.SpawnBackupWarpPoint(self, self.roomSettings.placedObjects[i]);
                }
            }
            
        }

        public static void Room_InitializeSentientRotPresenceInRoom(On.Room.orig_InitializeSentientRotPresenceInRoom orig, Room self, float amount)
        {
            bool flag = Custom.rainWorld.progression.miscProgressionData.beaten_Watcher_SentientRot;
            if (self.game.IsStorySession && self.game.StoryCharacter == LookerEnums.looker)
            {
                Custom.rainWorld.progression.miscProgressionData.beaten_Watcher_SentientRot = false;
            }
            orig(self, amount);
            Custom.rainWorld.progression.miscProgressionData.beaten_Watcher_SentientRot = flag;
        }

        public static bool PrinceFilterData_Active(On.PlacedObject.PrinceFilterData.orig_Active orig, PlacedObject.PrinceFilterData self, RoomSettings roomSettings, SlugcatStats.Timeline timelinePoint)
        {
            if (roomSettings.game == null || !roomSettings.game.IsStorySession || roomSettings.game.StoryCharacter == LookerEnums.looker)
            {
                return false;
            }
            return orig(self, roomSettings, timelinePoint);
        }
    }
}
