using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Brasov;
using Brasov.Content;
using Brasov.Jobs;
using Brasov.Net;
using Brasov.Sim;
using Brasov.World;
using Xunit;

namespace Brasov.Tests
{
    public class NetBufferTests
    {
        [Fact]
        public void WriterAndReaderRoundTrip()
        {
            var w = new NetWriter(4);
            w.U8(250).Bool(true).U16(65000).I16(-1234).I32(-123456789).I64(long.MinValue + 7).F32(3.25f).F64(-1e300)
             .Str("Strada Republicii, Șchei ăîâșț").Str(null).Bytes(new byte[] { 1, 2, 3 }).Vec2(new V2(1.5f, -2f)).Vec3(new V3(1, 2, 3))
             .Loc(new LocText("Same", "Same")).Loc(new LocText("Hello", "Salut"));
            var r = new NetReader(w.ToArray());
            Assert.Equal(250, r.U8());
            Assert.True(r.Bool());
            Assert.Equal(65000, r.U16());
            Assert.Equal(-1234, r.I16());
            Assert.Equal(-123456789, r.I32());
            Assert.Equal(long.MinValue + 7, r.I64());
            Assert.Equal(3.25f, r.F32(10f));
            Assert.Equal(-1e300, r.F64());
            Assert.Equal("Strada Republicii, Șchei ăîâșț", r.Str());
            Assert.Equal("", r.Str());
            Assert.Equal(new byte[] { 1, 2, 3 }, r.Bytes());
            var v2 = r.Vec2(100f);
            Assert.Equal(1.5f, v2.x);
            Assert.Equal(-2f, v2.y);
            Assert.Equal(3f, r.Vec3(100f).z);
            var same = r.Loc();
            Assert.Equal("Same", same.ro);
            Assert.Equal("Salut", r.Loc().ro);
            Assert.True(r.AtEnd);
        }

        [Fact]
        public void StringsAreCutAtCharacterBoundaries()
        {
            var w = new NetWriter();
            w.Str("ăăăăă", 5).Str("😀😀", 6);
            var r = new NetReader(w.ToArray());
            Assert.Equal("ăă", r.Str());
            Assert.Equal("😀", r.Str());
        }

        [Fact]
        public void BadInputThrowsFormatErrors()
        {
            var w = new NetWriter();
            w.I32(5);
            Assert.Throws<NetFormatException>(() => new NetReader(w.ToArray(), 0, 3).I32());
            var nan = new NetWriter();
            nan.F32(float.NaN).F32(5000f);
            var r = new NetReader(nan.ToArray());
            Assert.Throws<NetFormatException>(() => r.F32(10f));
            Assert.Throws<NetFormatException>(() => r.F32(10f));
            var longStr = new NetWriter();
            longStr.Str(new string('x', 100));
            Assert.Throws<NetFormatException>(() => new NetReader(longStr.ToArray()).Str(50));
            var badLen = new NetWriter();
            badLen.U16(500);
            Assert.Throws<NetFormatException>(() => new NetReader(badLen.ToArray()).Bytes());
        }

        [Fact]
        public void FramesSurviveAnyChunking()
        {
            var frames = new List<byte[]>();
            for (int i = 0; i < 3; i++)
            {
                var w = new NetWriter();
                w.I32(i).Str(new string('a', i * 3000), 10000);
                frames.Add(Protocol.Frame((MsgType)((int)MsgType.Chat + i), w));
            }
            var all = frames.SelectMany(f => f).ToArray();
            foreach (int chunk in new[] { 1, 3, 7, 4096, all.Length })
            {
                var fr = new FrameReader();
                var got = new List<(MsgType, byte[])>();
                for (int o = 0; o < all.Length; o += chunk)
                {
                    fr.Push(all, o, Math.Min(chunk, all.Length - o));
                    while (fr.TryRead(out var t, out var p)) got.Add((t, p));
                }
                Assert.Equal(3, got.Count);
                for (int i = 0; i < 3; i++)
                {
                    Assert.Equal((MsgType)((int)MsgType.Chat + i), got[i].Item1);
                    var r = new NetReader(got[i].Item2);
                    Assert.Equal(i, r.I32());
                    Assert.Equal(i * 3000, r.Str(10000).Length);
                }
                Assert.Equal(0, fr.Buffered);
            }
            var bad = new FrameReader();
            bad.Push(new byte[] { 0xFF, 0xFF, 0xFF, 0x7F, 1 }, 0, 5);
            Assert.Throws<NetFormatException>(() => bad.TryRead(out _, out _));
            var empty = new FrameReader();
            empty.Push(new byte[] { 0, 0, 0, 0 }, 0, 4);
            Assert.Throws<NetFormatException>(() => empty.TryRead(out _, out _));
        }

        static T RoundTrip<T>(Action<NetWriter> write, Func<NetReader, T> read)
        {
            var w = new NetWriter();
            write(w);
            var r = new NetReader(w.ToArray());
            var m = read(r);
            Assert.True(r.AtEnd, typeof(T).Name + " left unread bytes");
            return m;
        }

        [Fact]
        public void MessagesRoundTrip()
        {
            var look = new Appearance { gender = 1, skinTone = 3, hairStyle = 2, hairColor = 4, topColor = 7, bottomColor = 2, shoeColor = 1, topStyle = 2, height = 1.05f };
            var hello = RoundTrip(new HelloMsg { name = "Ioana", token = "abcdefghijklmnopqr", gameVersion = "1.0", dark = true, romanian = false, look = look }.Write, HelloMsg.Read);
            Assert.Equal("Ioana", hello.name);
            Assert.True(hello.dark);
            Assert.False(hello.romanian);
            Assert.Equal(7, hello.look.topColor);
            Assert.Equal(1.05f, hello.look.height, 3);

            // Out-of-range appearance values from a hostile client are clamped.
            var w = new NetWriter();
            w.U8(9).U8(99).U8(99).U8(99).U8(99).U8(99).U8(99).U8(99).F32(5f);
            var clamped = Protocol.ReadLook(new NetReader(w.ToArray()));
            Assert.Equal(1, clamped.gender);
            Assert.Equal(5, clamped.skinTone);
            Assert.Equal(1.15f, clamped.height);

            var jobs = new JobProgress();
            jobs.Hire(JobCatalog.Get("courier"), new List<string> { Qualifications.LicenseB }, true, false, out _);
            var inv = new Inventory();
            inv.Add("covrig", 3);
            var welcome = new WelcomeMsg
            {
                playerId = 7, serverName = "Brașov 1", motd = "Salut", worldSeed = 1907, login = 12, day = 9842, minute = 615.5f, timeScale = 0.5f, dark = false, maxPlayers = 32,
                newPlayer = true, position = new V3(1150, 560, 2585), yaw = 90f,
                profile = new ProfileMsg { cash = 500, bank = 2500, jobsJson = MiniJson.Serialize(jobs.ToJson()), inventoryJson = MiniJson.Serialize(inv.ToJson()), qualifications = { "license_b" }, reason = new LocText("Hi", "Salut") },
            };
            welcome.players.Add(new PlayerInfo { id = 3, name = "Mihai", job = "taxi" });
            welcome.events.Add((ConstructionEventKind.Started, 42));
            var wm = RoundTrip(welcome.Write, WelcomeMsg.Read);
            Assert.Equal(7, wm.playerId);
            Assert.Equal("Brașov 1", wm.serverName);
            Assert.Equal(9842, wm.Time.day);
            Assert.Equal(2585f, wm.position.z);
            Assert.Equal("Mihai", wm.players[0].name);
            Assert.Equal("taxi", wm.players[0].job);
            Assert.Equal((ConstructionEventKind.Started, 42), wm.events[0]);
            Assert.Equal("courier", wm.profile.Jobs().employer);
            Assert.Equal(3, wm.profile.Items().Count("covrig"));
            Assert.Equal("Salut", wm.profile.reason.ro);

            var states = new StatesMsg { serverTime = 123456.789 };
            states.states.Add(new PlayerStateMsg { id = 3, seq = 65535, pos = new V3(1, 2, 3), yaw = 45f, speed = 12f, vehicle = "dacia_logan", anim = PlayerAnim.Drive, flags = PlayerFlags.InVehicle | PlayerFlags.Lights, wanted = 2 });
            var sm = RoundTrip(states.Write, StatesMsg.Read);
            Assert.Equal(123456.789, sm.serverTime);
            Assert.Equal("dacia_logan", sm.states[0].vehicle);
            Assert.Equal(PlayerFlags.InVehicle | PlayerFlags.Lights, sm.states[0].flags);
            Assert.Equal(2, sm.states[0].wanted);

            var board = new JobBoardMsg();
            board.offers.Add(new JobOffer { id = 5, jobId = "taxi", seed = 99, index = 3, from = new V2(1, 2), to = new V2(3, 4), distanceKm = 2.5f, pay = 31, expires = 200f });
            var bm = RoundTrip(board.Write, JobBoardMsg.Read);
            Assert.Equal(-1, bm.offers[0].claimedBy);
            Assert.Equal(2.5f, bm.offers[0].distanceKm);

            var sms = RoundTrip(new SmsMsg { from = "Ana", to = "Ion", text = "Ne vedem la Sfatului?", day = 3, minute = 20f, offline = true }.Write, SmsMsg.Read);
            Assert.Equal("Ne vedem la Sfatului?", sms.text);
            Assert.True(sms.offline);
            var smsJson = SmsMsg.FromJson(MiniJson.Parse(MiniJson.Serialize(sms.ToJson())));
            Assert.Equal("Ion", smsJson.to);

            var rec = new NewBuildingRecord { plotId = 11, stage = 2, style = BuildingStyle.Townhouse, floors = 9, seed = 5, wallTint = 3, startedLogin = 4, completedLogin = -1, developer = "Betonul Bârsei SRL", project = "Rezidența Tâmpa", pricePerSqm = 2100 };
            var cm = RoundTrip(new ConstructionMsg { reset = true, records = { rec } }.Write, ConstructionMsg.Read);
            var list = new List<NewBuildingRecord> { new NewBuildingRecord { plotId = 99 } };
            cm.ApplyTo(list);
            Assert.Single(list);
            Assert.Equal("Rezidența Tâmpa", list[0].project);
            var update = new ConstructionMsg { records = { new NewBuildingRecord { plotId = 11, stage = 3 }, new NewBuildingRecord { plotId = 12 } } };
            update.ApplyTo(list);
            Assert.Equal(2, list.Count);
            Assert.Equal(3, list.First(x => x.plotId == 11).stage);

            var news = new NewsMsg();
            news.items.Add(new NewsItem { id = "n1", day = 1, category = NewsCategory.Online, headline = new LocText("Headline", "Titlu"), body = new LocText("Body", "Text"), importance = 3 });
            var nm = RoundTrip(news.Write, NewsMsg.Read);
            Assert.Equal("Titlu", nm.items[0].headline.ro);
        }

        [Fact]
        public void NamesAndTextFromPlayersAreChecked()
        {
            Assert.True(Protocol.ValidName("Ștefan"));
            Assert.True(Protocol.ValidName("Ana Maria"));
            Assert.True(Protocol.ValidName("x_Brasov.99"));
            Assert.False(Protocol.ValidName("ab"));
            Assert.False(Protocol.ValidName("12345"));
            Assert.False(Protocol.ValidName(" Ana"));
            Assert.False(Protocol.ValidName("Ana  Maria"));
            Assert.False(Protocol.ValidName("Server"));
            Assert.False(Protocol.ValidName("Admin"));
            Assert.False(Protocol.ValidName("a<script>"));
            Assert.False(Protocol.ValidName("abcdefghijklmnopq"));
            Assert.Equal("salut lume", Protocol.CleanText("  salut‮\u0007 lume\n", 200));
            Assert.Equal(5, Protocol.CleanText("abcdefghij", 5).Length);
            Assert.Equal("", Protocol.CleanText(null, 5));
        }
    }

    public class VoiceTests
    {
        [Fact]
        public void MuLawErrorStaysSmall()
        {
            for (int x = short.MinValue; x <= short.MaxValue; x += 7)
            {
                short back = MuLaw.Decode(MuLaw.Encode((short)x));
                Assert.True(Math.Abs(back - x) <= Math.Abs(x) * 0.0625 + 8, $"{x} -> {back}");
            }
            Assert.Equal(0, Math.Abs(MuLaw.Decode(MuLaw.Encode(0))) / 9);
        }

        static float[] Sine(int rate, float freq, float seconds, float amp)
        {
            var a = new float[(int)(rate * seconds)];
            for (int i = 0; i < a.Length; i++) a[i] = amp * (float)Math.Sin(2 * Math.PI * freq * i / rate);
            return a;
        }

        static double Rms(IList<float> a, int skip = 0)
        {
            double s = 0;
            for (int i = skip; i < a.Count; i++) s += a[i] * a[i];
            return Math.Sqrt(s / Math.Max(1, a.Count - skip));
        }

        [Fact]
        public void ResamplerKeepsLengthAndLevel()
        {
            var input = Sine(48000, 440f, 0.5f, 0.5f);
            var down = new VoiceResampler(48000, 8000);
            var out8 = new List<float>();
            for (int o = 0; o < input.Length; o += 333) down.Process(input, o, Math.Min(333, input.Length - o), out8);
            Assert.InRange(out8.Count, 3998, 4002);
            Assert.InRange(Rms(out8, 100), 0.5 * 0.707 * 0.9, 0.5 * 0.707 * 1.1);

            var up = new VoiceResampler(8000, 44100);
            var out44 = new List<float>();
            var arr = out8.ToArray();
            up.Process(arr, 0, arr.Length, out44);
            // A streaming resampler holds back a few samples until more input arrives.
            Assert.InRange(out44.Count, (int)(4000 * 44100 / 8000.0) - 8, (int)(4000 * 44100 / 8000.0) + 3);
            Assert.InRange(Rms(out44, 500), 0.5 * 0.707 * 0.85, 0.5 * 0.707 * 1.15);
        }

        static byte[] Frame(short value)
        {
            var pcm = Enumerable.Repeat(value, Protocol.VoiceFrameSamples).ToArray();
            var b = new byte[pcm.Length];
            for (int i = 0; i < pcm.Length; i++) b[i] = MuLaw.Encode(pcm[i]);
            return b;
        }

        [Fact]
        public void JitterBufferReordersAndHidesLosses()
        {
            var jb = new VoiceJitterBuffer();
            var dst = new short[Protocol.VoiceFrameSamples];
            // Frames 65533..65538 (wrapping), delivered out of order, frame 65536 (= 0) lost.
            ushort[] order = { 65534, 65533, 65535, 2, 1 };
            foreach (var s in order) jb.Push(s, Frame((short)(1000 + (ushort)(s + 3) * 1000)));
            jb.Push(65534, Frame(-1)); // duplicate: ignored
            var values = new List<int>();
            var real = new List<bool>();
            for (int i = 0; i < 6; i++)
            {
                real.Add(jb.Pop(dst));
                values.Add(dst[0]);
            }
            Assert.Equal(new[] { true, true, true, false, true, true }, real);
            Assert.InRange(values[0], 1000 + 0 * 1000 - 100, 1000 + 0 * 1000 + 100);
            Assert.InRange(values[1], 1900, 2100);
            Assert.InRange(values[2], 2900, 3100);
            Assert.InRange(values[3], 1, 2000); // concealment: the last frame faded
            Assert.InRange(values[4], 4800, 5200);
            Assert.Equal(5, jb.Played);
            Assert.Equal(1, jb.Lost);
            // A frame arriving after its turn was played is dropped.
            jb.Push(65535, Frame(9999));
            Assert.Equal(0, jb.Buffered);
        }

        [Fact]
        public void VoiceActivityAndEncoder()
        {
            var vad = new VoiceActivityDetector();
            var rng = new Rng(3);
            var quiet = new float[160];
            int falseAlarms = 0;
            for (int f = 0; f < 50; f++)
            {
                for (int i = 0; i < quiet.Length; i++) quiet[i] = rng.Range(-0.002f, 0.002f);
                if (vad.Process(quiet, 0, 160, 0.02f)) falseAlarms++;
            }
            Assert.True(falseAlarms <= 1, "silence detected as speech " + falseAlarms + " times");
            var loud = Sine(8000, 300f, 0.02f, 0.3f);
            Assert.True(vad.Process(loud, 0, 160, 0.02f));
            // Hangover keeps short pauses inside a sentence, then it stops.
            Assert.True(vad.Process(quiet, 0, 160, 0.02f));
            bool stopped = false;
            for (int f = 0; f < 40 && !stopped; f++) stopped = !vad.Process(quiet, 0, 160, 0.02f);
            Assert.True(stopped);

            var enc = new VoiceEncoder(48000);
            var sent = new List<(ushort seq, byte[] data)>();
            var silence = new float[48000];
            for (int i = 0; i < silence.Length; i++) silence[i] = rng.Range(-0.001f, 0.001f);
            enc.Feed(silence, 0, silence.Length, (s, d) => sent.Add((s, d)));
            Assert.True(sent.Count <= 2);
            sent.Clear();
            var speech = Sine(48000, 220f, 0.5f, 0.4f);
            enc.Feed(speech, 0, speech.Length, (s, d) => sent.Add((s, d)));
            Assert.InRange(sent.Count, 23, 26); // 0.5 s = 25 frames of 20 ms
            Assert.All(sent, x => Assert.Equal(160, x.data.Length));
            Assert.True(sent.Zip(sent.Skip(1), (a, b) => (ushort)(b.seq - a.seq) == 1).All(x => x));

            // Played back in real time: one frame arrives, one frame's worth of audio is read.
            var playback = new VoicePlayback(48000);
            var played = new List<float>();
            var chunk = new float[960];
            foreach (var (seq, data) in sent)
            {
                playback.Push(seq, data);
                playback.Read(chunk, 0, chunk.Length);
                played.AddRange(chunk);
            }
            for (int i = 0; i < 3; i++)
            {
                playback.Read(chunk, 0, chunk.Length);
                played.AddRange(chunk);
            }
            int start = played.FindIndex(x => Math.Abs(x) > 0.05f);
            Assert.InRange(start, 960, 3 * 960 + 100); // the jitter buffer waits for a few frames first
            Assert.InRange(Rms(played.GetRange(start, sent.Count * 960 - 2000)), 0.4 * 0.707 * 0.85, 0.4 * 0.707 * 1.15);
        }
    }

    public class LanTests
    {
        [Fact]
        public void PacketsRoundTripAndGarbageIsIgnored()
        {
            var p = LanPacket.Build("Server Șchei", 7777, 3, 32, true);
            Assert.True(LanPacket.TryParse(p, p.Length, "192.168.1.20", out var info));
            Assert.Equal("Server Șchei", info.name);
            Assert.Equal(7777, info.port);
            Assert.Equal(3, info.players);
            Assert.True(info.dark);
            Assert.True(info.Compatible);
            Assert.Equal("192.168.1.20:7777", info.Key);
            Assert.False(LanPacket.TryParse(new byte[] { 1, 2, 3 }, 3, "x", out _));
            var tampered = (byte[])p.Clone();
            tampered[0] = (byte)'X';
            Assert.False(LanPacket.TryParse(tampered, tampered.Length, "x", out _));
            Assert.False(LanPacket.TryParse(p, 12, "x", out _));
        }

        [Fact]
        public void BeaconIsDiscovered()
        {
            using (var discovery = new LanDiscovery(0))
            using (new LanBeacon(discovery.Port, () => LanPacket.Build("Test LAN", 7777, 2, 16, false), IPAddress.Loopback))
            {
                var sw = Stopwatch.StartNew();
                List<LanServerInfo> found;
                while ((found = discovery.Servers()).Count == 0 && sw.ElapsedMilliseconds < 5000) Thread.Sleep(20);
                Assert.Single(found);
                Assert.Equal("Test LAN", found[0].name);
                Assert.Equal(2, found[0].players);
                Assert.Equal("127.0.0.1", found[0].address);
            }
        }
    }

    public class ServerStoreTests
    {
        [Fact]
        public void JsonParserRejectsDamagedText()
        {
            var obj = MiniJson.Parse("{ \"a\": [1, 2.5, -3e2, true, false, null, \"x\\u00e9\\n\"], \"b\": {} , \"c\": [] }") as Dictionary<string, object>;
            Assert.NotNull(obj);
            var a = (List<object>)obj["a"];
            Assert.Equal(1L, a[0]);
            Assert.Equal(2.5, a[1]);
            Assert.Equal(-300.0, a[2]);
            Assert.Equal(true, a[3]);
            Assert.Null(a[5]);
            Assert.Equal("xé\n", a[6]);
            Assert.Empty((Dictionary<string, object>)obj["b"]);
            foreach (var bad in new[] { "{ broken", "{\"a\":1", "[1,2", "\"abc", "tru", "{\"a\" 1}", "1 2", "{\"a\":1,}", "[1,]", "{a:1}", "-", "\"\\u12\"", "[" })
            {
                Assert.Throws<FormatException>(() => MiniJson.Parse(bad));
                Assert.False(MiniJson.TryParse(bad, out _));
            }
            Assert.Throws<FormatException>(() => MiniJson.Parse(new string('[', 500) + new string(']', 500)));
            var save = new Dictionary<string, object> { { "nan", double.NaN }, { "big", 1e30f }, { "s", "ghilimele \" și \\ backslash" } };
            var back = (Dictionary<string, object>)MiniJson.Parse(MiniJson.Serialize(save, true));
            Assert.Equal(0L, back["nan"]);
            Assert.Equal("ghilimele \" și \\ backslash", back["s"]);
        }

        [Fact]
        public void ProfilesKeepTokensAndProgress()
        {
            var p = new PlayerProfile { name = "Ștefan", created = 5 };
            p.SetToken("secret-token-1234567890");
            Assert.True(p.CheckToken("secret-token-1234567890"));
            Assert.False(p.CheckToken("secret-token-1234567891"));
            Assert.False(p.CheckToken(null));
            Assert.DoesNotContain("secret", MiniJson.Serialize(p.ToJson()));
            p.jobs.Hire(JobCatalog.Get("courier"), p.qualifications, true, false, out _);
            p.inventory.Add("covrig", 2);
            p.inbox.Add(new SmsMsg { from = "Ana", to = "Ștefan", text = "Salut!" });
            p.hasPosition = true;
            p.position = new V3(10, 20, 30);
            Assert.True(p.Pay(600));
            Assert.Equal(0, p.cash);
            Assert.Equal(2400, p.bank);
            Assert.False(p.Pay(1000000));
            Assert.Equal(2400, p.Take(5000));
            Assert.Equal(0, p.Total);
            var back = PlayerProfile.FromJson(MiniJson.Parse(MiniJson.Serialize(p.ToJson())));
            Assert.True(back.CheckToken("secret-token-1234567890"));
            Assert.Equal("courier", back.jobs.employer);
            Assert.Equal(2, back.inventory.Count("covrig"));
            Assert.Equal("Salut!", back.inbox[0].text);
            Assert.Equal(30f, back.position.z);
            Assert.True(back.CleanRecord(10));
        }

        [Fact]
        public void FilesOnDiskRoundTrip()
        {
            string dir = Path.Combine(Path.GetTempPath(), "brasov-store-" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new ServerStore(dir);
                Assert.Equal(ServerStore.FileKey("Ana"), ServerStore.FileKey("ana"));
                Assert.NotEqual(ServerStore.FileKey("Ștefan"), ServerStore.FileKey("Stefan"));
                Assert.Matches("^[a-z0-9_]+$", ServerStore.FileKey("../../etc/passwd"));
                store.SavePlayer(new PlayerProfile { name = "Ștefan", bank = 1 });
                store.SavePlayer(new PlayerProfile { name = "Stefan", bank = 2 });
                Assert.Equal(1, store.LoadPlayer("ștefan").bank);
                Assert.Equal(2, store.LoadPlayer("Stefan").bank);
                Assert.True(store.PlayerExists("STEFAN"));
                Assert.Null(store.LoadPlayer("Nobody"));
                store.SavePlayer(new PlayerProfile { name = "Stefan", bank = 3 });
                Assert.Equal(3, new ServerStore(dir).LoadPlayer("Stefan").bank);

                var now = new DateTime(2026, 12, 12, 18, 30, 0);
                var world = store.LoadWorld(77, now);
                Assert.Equal(77, world.seed);
                Assert.Equal(GameTime.FromDateTime(now).day, world.day);
                world.login = 9;
                world.records.Add(new NewBuildingRecord { plotId = 3, stage = 1, project = "Turnul Bârsei" });
                world.log.Add(new ConstructionLogEntry { login = 9, kind = ConstructionEventKind.Started, plotId = 3 });
                world.bans.Add("troll");
                store.SaveWorld(world);
                var again = new ServerStore(dir).LoadWorld(1, now);
                Assert.Equal(77, again.seed);
                Assert.Equal(9, again.login);
                Assert.Equal("Turnul Bârsei", again.records[0].project);
                Assert.Equal(ConstructionEventKind.Started, again.log[0].kind);
                Assert.Contains("troll", again.bans);

                File.WriteAllText(Path.Combine(dir, "world.json"), "{ broken");
                var fresh = new ServerStore(dir).LoadWorld(5, now);
                Assert.Equal(5, fresh.seed);
                Assert.True(File.Exists(Path.Combine(dir, "world.json.broken")));
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch (Exception) { }
            }
        }
    }

    /// <summary>A server on a free port plus clients, polled together.</summary>
    sealed class Harness : IDisposable
    {
        public readonly GameServer server;
        public readonly List<GameClient> clients = new List<GameClient>();
        public readonly List<string> log = new List<string>();

        public Harness(CityLayout city, ServerStore store = null, Action<ServerConfig> tweak = null)
        {
            var cfg = new ServerConfig
            {
                name = "Test Brașov", port = 0, lanBeacon = false, maxTravelSpeed = 1e6f, localTaskSeconds = 0f, constructionCooldownSeconds = 0f, tickRate = 30f,
            };
            tweak?.Invoke(cfg);
            server = new GameServer(cfg, city, store ?? ServerStore.InMemory());
            server.Log += l => { lock (log) log.Add(l); };
            server.Start();
        }

        public static string TokenFor(string name) => "test-token-" + name + "-0123456789abcdef";

        public async Task<GameClient> Join(string name, bool dark = false, string token = null)
        {
            var (c, r) = await TryJoin(name, dark, token);
            Assert.True(r.ok, name + " could not join: " + r.message.en);
            return c;
        }

        public async Task<(GameClient client, ConnectResult result)> TryJoin(string name, bool dark = false, string token = null, int version = Protocol.Version)
        {
            var c = new GameClient();
            clients.Add(c);
            var r = await c.ConnectAsync("127.0.0.1", server.Port, new HelloMsg { name = name, token = token ?? TokenFor(name), dark = dark, version = version, gameVersion = "test" });
            return (c, r);
        }

        public bool WaitUntil(Func<bool> condition, int timeoutMs = 5000)
        {
            var sw = Stopwatch.StartNew();
            while (true)
            {
                foreach (var c in clients.ToArray()) c.Poll();
                if (condition()) return true;
                if (sw.ElapsedMilliseconds > timeoutMs) return false;
                Thread.Sleep(5);
            }
        }

        /// <summary>Keeps polling for a while (to show that something does NOT arrive).</summary>
        public void Settle(int ms = 250) => WaitUntil(() => false, ms);

        public void Leave(GameClient c, int expectOnline)
        {
            c.Disconnect();
            Assert.True(WaitUntil(() => server.OnlineCount == expectOnline), "the server still lists the player");
        }

        public void Dispose()
        {
            foreach (var c in clients) c.Disconnect();
            server.Stop();
        }
    }

    [Collection("city")]
    public class ServerTests
    {
        readonly CityLayout _city;
        public ServerTests(CityFixture f) { _city = f.City; }

        static PlayerStateMsg State(float x, float z, float yaw = 0f) =>
            new PlayerStateMsg { pos = new V3(x, 600f, z), yaw = yaw, speed = 1.4f, vehicle = "", anim = PlayerAnim.Walk };

        [Fact]
        public async Task PlayersSeeEachOtherMoveAndChat()
        {
            using (var h = new Harness(_city))
            {
                var a = await h.Join("Ana");
                Assert.True(a.Welcome.newPlayer);
                Assert.Equal("Test Brașov", a.Welcome.serverName);
                Assert.Equal(2500, a.Profile.bank);
                Assert.Contains(Qualifications.LicenseB, a.Profile.qualifications);
                var station = BrasovMap.Poi("train_station").position;
                Assert.True(V2.Distance(new V2(a.Welcome.position.x, a.Welcome.position.z), station) < 10f, "new players start at the train station");

                var joined = new List<string>();
                var chat = new List<ChatMsg>();
                a.PlayerJoined += p => joined.Add(p.Name);
                a.ChatReceived += m => chat.Add(m);
                var b = await h.Join("Bogdan");
                Assert.Contains(b.Welcome.players, p => p.name == "Ana");
                Assert.True(h.WaitUntil(() => joined.Contains("Bogdan")));
                Assert.True(h.WaitUntil(() => chat.Any(m => m.system && m.Display(true).Contains("Bogdan"))));
                Assert.True(h.WaitUntil(() => h.server.OnlineCount == 2));

                // A walks along Republicii; B sees it, smoothly.
                for (int i = 0; i < 10; i++)
                {
                    a.SendState(State(500f + i, 700f, 90f), true);
                    Thread.Sleep(30);
                }
                var ra = b.Players[a.MyId];
                Assert.True(h.WaitUntil(() => ra.hasState && ra.latest.pos.x >= 509f));
                Assert.True(ra.SnapshotCount >= 2);
                Assert.True(ra.Sample(b.RenderTime, out var pos, out var yaw, out var speed));
                Assert.InRange(pos.x, 495f, 512f);
                Assert.Equal(700f, pos.z, 1);
                Assert.Equal(90f, yaw, 1);
                Assert.False(b.Players.ContainsKey(b.MyId));
                Assert.InRange(b.ServerTime, 0.0, 600.0);

                var bChat = new List<ChatMsg>();
                b.ChatReceived += m => bChat.Add(m);
                a.SendChat("Bună! Ne vedem la Turnul Alb?");
                Assert.True(h.WaitUntil(() => bChat.Any(m => !m.system && m.from == "Ana" && m.text == "Bună! Ne vedem la Turnul Alb?")));
                a.SendChat("/me bea un ceai");
                Assert.True(h.WaitUntil(() => bChat.Any(m => m.text == "* Ana bea un ceai")));
                var notices = new List<NoticeMsg>();
                b.NoticeReceived += n => notices.Add(n);
                b.SendChat("/w Ana doar pentru tine");
                Assert.True(h.WaitUntil(() => chat.Any(m => m.text == "doar pentru tine" && m.from.StartsWith("Bogdan"))));
                b.SendChat("/online");
                Assert.True(h.WaitUntil(() => notices.Any(n => n.text.en.Contains("Ana") && n.text.en.Contains("Bogdan"))));

                var emotes = new List<Emote>();
                b.EmoteReceived += (p, e) => emotes.Add(e);
                a.SendEmote(Emote.Wave);
                Assert.True(h.WaitUntil(() => emotes.Contains(Emote.Wave)));

                var left = new List<string>();
                a.PlayerLeft += p => left.Add(p.Name);
                h.Leave(b, 1);
                Assert.True(h.WaitUntil(() => left.Contains("Bogdan")));
                Assert.Empty(a.Players);
            }
        }

        [Fact]
        public async Task ChatIsRateLimitedAndCleaned()
        {
            using (var h = new Harness(_city))
            {
                var a = await h.Join("Ana");
                var b = await h.Join("Bogdan");
                var got = new List<ChatMsg>();
                var warnings = new List<NoticeMsg>();
                b.ChatReceived += m => { if (!m.system) got.Add(m); };
                a.NoticeReceived += n => warnings.Add(n);
                for (int i = 0; i < 10; i++) a.SendChat("mesaj " + i + "\u0007‮");
                Assert.True(h.WaitUntil(() => warnings.Count >= 3));
                h.Settle();
                Assert.InRange(got.Count, 5, 6);
                Assert.Equal("mesaj 0", got[0].text);
            }
        }

        [Fact]
        public async Task CallsConnectAndCarryVoice()
        {
            using (var h = new Harness(_city, null, c => c.ringSeconds = 0.6f))
            {
                var c0 = await h.Join("Cosmin");
                h.Leave(c0, 0);
                var a = await h.Join("Ana");
                var b = await h.Join("Bogdan");
                var d = await h.Join("Doina");

                var incoming = new List<CallIncomingMsg>();
                b.CallIncoming += m => incoming.Add(m);
                Assert.True(a.Call("bogdan"));
                Assert.False(a.Call("Doina"));
                Assert.True(h.WaitUntil(() => incoming.Count == 1 && a.CallState == CallStatus.Ringing && a.CallId != 0));
                Assert.Equal("Ana", incoming[0].from);
                Assert.Equal(a.MyId, incoming[0].fromId);

                var dStatus = new List<CallStatusMsg>();
                d.CallStatusChanged += m => dStatus.Add(m);
                d.Call("Bogdan");
                Assert.True(h.WaitUntil(() => dStatus.Any(m => m.status == CallStatus.Busy)));
                Assert.Equal(0, d.CallId);

                b.AnswerCall(true);
                Assert.True(h.WaitUntil(() => a.InCall && b.InCall));
                Assert.Equal("Bogdan", a.CallPeer);
                Assert.Equal("Ana", b.CallPeer);

                var voice = new List<VoiceMsg>();
                b.VoiceReceived += v => voice.Add(v);
                var frame = new byte[160];
                for (int i = 0; i < frame.Length; i++) frame[i] = (byte)i;
                var sender = Task.Run(() => { for (ushort s = 0; s < 5; s++) a.SendVoice(s, frame); });
                await sender;
                Assert.True(h.WaitUntil(() => voice.Count == 5));
                Assert.Equal(frame, voice[4].data);
                Assert.Equal(a.MyId, voice[0].fromId);
                Assert.Equal(4, voice[4].seq);

                var aStatus = new List<CallStatusMsg>();
                a.CallStatusChanged += m => aStatus.Add(m);
                b.HangUp();
                Assert.True(h.WaitUntil(() => aStatus.Any(m => m.status == CallStatus.Ended)));
                Assert.False(a.InCall);
                Assert.Equal(0, a.CallId);

                aStatus.Clear();
                a.Call("Cosmin");
                Assert.True(h.WaitUntil(() => aStatus.Any(m => m.status == CallStatus.Offline)));
                aStatus.Clear();
                a.Call("Nimeni");
                Assert.True(h.WaitUntil(() => aStatus.Any(m => m.status == CallStatus.NotFound)));
                aStatus.Clear();
                a.Call("Ana");
                Assert.True(h.WaitUntil(() => aStatus.Any(m => m.status == CallStatus.NotFound)));

                // Nobody answers: both sides get a missed call.
                aStatus.Clear();
                var dCalls = new List<CallIncomingMsg>();
                d.CallIncoming += m => dCalls.Add(m);
                var dEnd = new List<CallStatusMsg>();
                d.CallStatusChanged += m => dEnd.Add(m);
                a.Call("Doina");
                Assert.True(h.WaitUntil(() => dCalls.Count == 1));
                Assert.True(h.WaitUntil(() => aStatus.Any(m => m.status == CallStatus.Missed) && dEnd.Any(m => m.status == CallStatus.Missed)));
                Assert.Equal(0, d.CallId);
                Assert.Null(d.IncomingCall);

                // Declined.
                aStatus.Clear();
                a.Call("Doina");
                Assert.True(h.WaitUntil(() => dCalls.Count == 2));
                d.AnswerCall(false);
                Assert.True(h.WaitUntil(() => aStatus.Any(m => m.status == CallStatus.Declined)));

                // A caller who leaves ends the call for the other side.
                b.Call("Doina");
                Assert.True(h.WaitUntil(() => dCalls.Count == 3));
                d.AnswerCall(true);
                Assert.True(h.WaitUntil(() => d.InCall));
                h.Leave(b, 2);
                Assert.True(h.WaitUntil(() => !d.InCall && d.CallId == 0));
            }
        }

        [Fact]
        public async Task TextsWaitForOfflinePlayers()
        {
            using (var h = new Harness(_city))
            {
                var a = await h.Join("Ana");
                var b = await h.Join("Bogdan");
                var got = new List<SmsMsg>();
                b.SmsReceived += m => got.Add(m);
                a.SendSms("Bogdan", "Vii la meci diseară?");
                Assert.True(h.WaitUntil(() => got.Count == 1));
                Assert.Equal("Ana", got[0].from);
                Assert.False(got[0].offline);
                Assert.Equal("Vii la meci diseară?", got[0].text);

                h.Leave(b, 1);
                var notices = new List<NoticeMsg>();
                a.NoticeReceived += n => notices.Add(n);
                a.SendSms("bogdan", "Am luat bilete!");
                Assert.True(h.WaitUntil(() => notices.Any(n => n.text.en.Contains("offline"))));
                a.SendSms("Nimeni", "alo?");
                Assert.True(h.WaitUntil(() => notices.Any(n => n.text.ro.Contains("nu există"))));

                var b2 = new GameClient();
                h.clients.Add(b2);
                var later = new List<SmsMsg>();
                b2.SmsReceived += m => later.Add(m);
                var r = await b2.ConnectAsync("127.0.0.1", h.server.Port, new HelloMsg { name = "Bogdan", token = Harness.TokenFor("Bogdan") });
                Assert.True(r.ok);
                Assert.False(b2.Welcome.newPlayer);
                Assert.True(h.WaitUntil(() => later.Count == 1));
                Assert.True(later[0].offline);
                Assert.Equal("Am luat bilete!", later[0].text);
                Assert.Equal("Bogdan", later[0].to);
            }
        }

        static JobOffer Claimable(GameClient c)
        {
            foreach (var o in c.Offers)
            {
                var job = JobCatalog.Get(o.jobId);
                if (o.claimedBy < 0 && job != null && JobRules.CanApply(job, c.Profile.qualifications, true, false, out _)) return o;
            }
            return null;
        }

        static async Task<JobOffer> PrepareForOffer(Harness h, GameClient c)
        {
            Assert.True(h.WaitUntil(() => Claimable(c) != null), "no job on the board");
            var offer = Claimable(c);
            var job = JobCatalog.Get(offer.jobId);
            if (!job.IsGig)
            {
                c.Hire(job.id);
                Assert.True(h.WaitUntil(() => c.Profile.Jobs().employer == job.id));
            }
            await Task.Yield();
            return offer;
        }

        [Fact]
        public async Task BoardJobsGoToTheFirstClaimAndPay()
        {
            using (var h = new Harness(_city))
            {
                var a = await h.Join("Ana");
                var b = await h.Join("Bogdan");
                Assert.True(h.WaitUntil(() => a.Offers.Count >= 6));
                foreach (var o in a.Offers)
                {
                    var job = JobCatalog.Get(o.jobId);
                    Assert.NotNull(job);
                    Assert.False(job.darkOnly);
                    Assert.True(o.pay > 0);
                    Assert.True(o.distanceKm > 0f);
                    Assert.True(BrasovMap.InBounds(o.from) && BrasovMap.InBounds(o.to));
                    // Clients rebuild the same task from the seed.
                    var task = o.Task(_city);
                    Assert.NotNull(task);
                    Assert.Equal(o.to.x, task.steps[task.steps.Count - 1].pos.x, 1);
                }

                var offer = await PrepareForOffer(h, a);
                var job0 = JobCatalog.Get(offer.jobId);
                if (!job0.IsGig)
                {
                    b.Hire(job0.id);
                    Assert.True(h.WaitUntil(() => b.Profile.Jobs().employer == job0.id));
                }
                var aRes = new List<JobResultMsg>();
                var bRes = new List<JobResultMsg>();
                a.JobResult += r => aRes.Add(r);
                b.JobResult += r => bRes.Add(r);
                a.ClaimJob(offer.id);
                Assert.True(h.WaitUntil(() => aRes.Count == 1));
                Assert.True(aRes[0].ok, aRes[0].message.en);
                b.ClaimJob(offer.id);
                Assert.True(h.WaitUntil(() => bRes.Count == 1));
                Assert.False(bRes[0].ok);
                Assert.True(h.WaitUntil(() => b.Offers.Any(o => o.id == offer.id && o.claimedBy == a.MyId)));
                Assert.Equal(offer.id, a.MyOffer().id);

                // Someone else can't hand it in.
                b.FinishJob(offer.id, offer.jobId, 1f, offer.distanceKm, false);
                Assert.True(h.WaitUntil(() => bRes.Count == 2));
                Assert.False(bRes[1].ok);

                long bankBefore = a.Profile.bank;
                a.FinishJob(offer.id, offer.jobId, 0.9f, offer.distanceKm, false);
                Assert.True(h.WaitUntil(() => aRes.Count == 2));
                Assert.True(aRes[1].ok, aRes[1].message.en);
                Assert.True(aRes[1].pay > 0);
                Assert.True(h.WaitUntil(() => a.Profile.bank == bankBefore + aRes[1].pay + aRes[1].tips));
                Assert.True(h.WaitUntil(() => a.Offers.All(o => o.id != offer.id)));
                Assert.True(a.Profile.Jobs().Record(offer.jobId).xp > 0);

                // A task of your own job (offer 0) needs the job.
                var cRes = new List<JobResultMsg>();
                var c = await h.Join("Cosmin");
                c.JobResult += r => cRes.Add(r);
                c.FinishJob(0, "courier", 1f, 3f, false);
                Assert.True(h.WaitUntil(() => cRes.Count == 1));
                Assert.False(cRes[0].ok);
                c.Hire("courier");
                Assert.True(h.WaitUntil(() => c.Profile.Jobs().employer == "courier"));
                c.FinishJob(0, "courier", 1f, 300f, false);
                Assert.True(h.WaitUntil(() => cRes.Count == 2));
                Assert.True(cRes[1].ok);
                c.QuitJob();
                Assert.True(h.WaitUntil(() => c.Profile.Jobs().employer == null));
            }
        }

        [Fact]
        public async Task ImpossiblyFastJobsAreRefused()
        {
            using (var h = new Harness(_city, null, c => { c.maxTravelSpeed = 70f; c.localTaskSeconds = 30f; }))
            {
                var a = await h.Join("Ana");
                var offer = await PrepareForOffer(h, a);
                var res = new List<JobResultMsg>();
                a.JobResult += r => res.Add(r);
                a.ClaimJob(offer.id);
                Assert.True(h.WaitUntil(() => res.Count == 1 && res[0].ok));
                a.FinishJob(offer.id, offer.jobId, 1f, offer.distanceKm, false);
                Assert.True(h.WaitUntil(() => res.Count == 2));
                Assert.False(res[1].ok);
                Assert.Equal(0, res[1].pay);
                Assert.Equal(2500, a.Profile.bank);

                a.Hire("courier");
                Assert.True(h.WaitUntil(() => a.Profile.Jobs().employer == "courier"));
                a.FinishJob(0, "courier", 1f, 2f, false);
                a.FinishJob(0, "courier", 1f, 2f, false);
                Assert.True(h.WaitUntil(() => res.Count == 4));
                Assert.True(res[2].ok);
                Assert.False(res[3].ok);
            }
        }

        [Fact]
        public async Task MoneyCanBeSentToOnlineAndOfflinePlayers()
        {
            using (var h = new Harness(_city))
            {
                var c0 = await h.Join("Cosmin");
                h.Leave(c0, 0);
                var a = await h.Join("Ana");
                var b = await h.Join("Bogdan");
                LocText bReason = default;
                b.ProfileChanged += p => bReason = p.reason;
                a.Transfer("Bogdan", 1000, "pentru chirie");
                Assert.True(h.WaitUntil(() => b.Profile.bank == 3500 && a.Profile.bank == 1500));
                Assert.Contains("pentru chirie", bReason.ro);

                var notices = new List<NoticeMsg>();
                a.NoticeReceived += n => notices.Add(n);
                a.Transfer("Bogdan", 999999);
                Assert.True(h.WaitUntil(() => notices.Count == 1));
                a.Transfer("Bogdan", -50);
                a.Transfer("Nimeni", 10);
                Assert.True(h.WaitUntil(() => notices.Count == 2));
                h.Settle();
                Assert.Equal(1500, a.Profile.bank);
                Assert.Equal(3500, b.Profile.bank);

                a.Transfer("Cosmin", 200, "cadou");
                Assert.True(h.WaitUntil(() => a.Profile.bank == 1300));
                var c = new GameClient();
                h.clients.Add(c);
                var sms = new List<SmsMsg>();
                c.SmsReceived += m => sms.Add(m);
                Assert.True((await c.ConnectAsync("127.0.0.1", h.server.Port, new HelloMsg { name = "Cosmin", token = Harness.TokenFor("Cosmin") })).ok);
                Assert.Equal(2700, c.Profile.bank);
                Assert.True(h.WaitUntil(() => sms.Any(m => m.from == "Banca Bârsei" && m.text.Contains("cadou"))));
            }
        }

        [Fact]
        public async Task ProgressSurvivesARestart()
        {
            string dir = Path.Combine(Path.GetTempPath(), "brasov-server-" + Guid.NewGuid().ToString("N"));
            try
            {
                long bank;
                int login;
                using (var h = new Harness(_city, new ServerStore(dir)))
                {
                    var a = await h.Join("Ana");
                    a.Hire("food_delivery");
                    Assert.True(h.WaitUntil(() => a.Profile.Jobs().records.ContainsKey("food_delivery")));
                    var res = new List<JobResultMsg>();
                    a.JobResult += r => res.Add(r);
                    a.FinishJob(0, "food_delivery", 1f, 3f, false);
                    Assert.True(h.WaitUntil(() => res.Count == 1 && a.Profile.bank > 2500), res.Count > 0 ? res[0].message.en : "no result");
                    bank = a.Profile.bank;
                    a.Buy("covrig", 2);
                    Assert.True(h.WaitUntil(() => a.Profile.Items().Count("covrig") == 2));
                    a.Consume("covrig");
                    Assert.True(h.WaitUntil(() => a.Profile.Items().Count("covrig") == 1));
                    long cash = a.Profile.cash;
                    a.SendState(State(1234f, 2345f, 180f), true);
                    h.Settle(150);
                    h.Leave(a, 0);
                    login = h.server.WorldLogin;
                    Assert.True(cash < 500);
                }
                using (var h = new Harness(_city, new ServerStore(dir)))
                {
                    var a = await h.Join("Ana");
                    Assert.False(a.Welcome.newPlayer);
                    Assert.Equal(1234f, a.Welcome.position.x, 1);
                    Assert.Equal(2345f, a.Welcome.position.z, 1);
                    Assert.Equal(180f, a.Welcome.yaw, 1);
                    Assert.Equal(bank, a.Profile.bank);
                    Assert.Equal(1, a.Profile.Items().Count("covrig"));
                    Assert.True(a.Profile.Jobs().Record("food_delivery").xp > 0);
                    Assert.Equal(login + 1, a.WorldLogin);
                    var (thief, r) = await h.TryJoin("Ana", false, "another-token-0000000000");
                    Assert.False(r.ok);
                }
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch (Exception) { }
            }
        }

        [Fact]
        public async Task LoginsAreChecked()
        {
            using (var h = new Harness(_city, null, c => c.maxPlayers = 2))
            {
                var (_, badVersion) = await h.TryJoin("Ana", version: 999);
                Assert.Equal(RejectReason.BadVersion, badVersion.reject);
                Assert.Contains("999", badVersion.message.en);
                var (_, badName) = await h.TryJoin("ab");
                Assert.Equal(RejectReason.BadName, badName.reject);
                var (_, reserved) = await h.TryJoin("Server");
                Assert.Equal(RejectReason.BadName, reserved.reject);
                var (_, noToken) = await h.TryJoin("Ana", token: "short");
                Assert.Equal(RejectReason.BadToken, noToken.reject);

                var a = await h.Join("Ana");
                var (_, taken) = await h.TryJoin("ana", token: "someone-elses-token-123456");
                Assert.Equal(RejectReason.NameInUse, taken.reject);
                Assert.False(string.IsNullOrEmpty(taken.message.ro));

                var b = await h.Join("Bogdan");
                var (_, full) = await h.TryJoin("Cosmin");
                Assert.Equal(RejectReason.ServerFull, full.reject);

                // The same player logging in again (e.g. after a crash) replaces the old session.
                LocText why = default;
                a.Disconnected += reason => why = reason;
                var bLeft = new List<string>();
                b.PlayerLeft += p => bLeft.Add(p.Name);
                var bChat = new List<ChatMsg>();
                b.ChatReceived += m => bChat.Add(m);
                var a2 = await h.Join("Ana");
                Assert.True(h.WaitUntil(() => a.Status == ClientStatus.Disconnected));
                Assert.Contains("another place", why.en);
                Assert.False(a2.Welcome.newPlayer);
                Assert.True(h.WaitUntil(() => bLeft.Contains("Ana") && b.Players.Values.Any(p => p.Name == "Ana" && p.id == a2.MyId)));
                h.Settle(150);
                Assert.DoesNotContain(bChat, m => m.system && m.text.Contains("left"));
                Assert.Equal(2, h.server.OnlineCount);
            }
        }

        [Fact]
        public async Task AdminCanKickBanAndShutDown()
        {
            using (var h = new Harness(_city))
            {
                var a = await h.Join("Ana");
                var b = await h.Join("Bogdan");
                LocText why = default;
                a.Disconnected += r => why = r;
                h.server.KickPlayer("ana", "spam");
                Assert.True(h.WaitUntil(() => a.Status == ClientStatus.Disconnected));
                Assert.Contains("spam", why.en);
                Assert.True(h.WaitUntil(() => h.server.OnlineCount == 1));

                h.server.BanPlayer("Ana");
                Assert.True(h.WaitUntil(() => h.log.Any(l => l.Contains("banned"))));
                var (_, banned) = await h.TryJoin("Ana");
                Assert.Equal(RejectReason.Banned, banned.reject);
                h.server.Unban("ANA");
                Assert.True(h.WaitUntil(() => h.log.Any(l => l.Contains("no longer banned"))));
                var a2 = await h.Join("Ana");

                var news = new List<NewsMsg>();
                b.NewsReceived += m => news.Add(m);
                h.server.PostNews("Concert pe Tâmpa", "Sâmbătă seara, în Piața Sfatului.");
                Assert.True(h.WaitUntil(() => news.Count == 1));
                Assert.Equal("Concert pe Tâmpa", b.News.Last().headline.ro);
                Assert.Equal(NewsCategory.Online, b.News.Last().category);

                var serverSays = new List<ChatMsg>();
                b.ChatReceived += m => serverSays.Add(m);
                h.server.Say("Restart în 5 minute");
                Assert.True(h.WaitUntil(() => serverSays.Any(m => m.system && m.text.Contains("Restart"))));

                LocText bye = default;
                b.Disconnected += r => bye = r;
                h.server.Stop();
                Assert.True(h.WaitUntil(() => b.Status == ClientStatus.Disconnected && a2.Status == ClientStatus.Disconnected));
                Assert.Contains("shutting down", bye.en);
            }
        }

        [Fact]
        public async Task NewBuildingsAppearOnLoginAndStayInSync()
        {
            using (var h = new Harness(_city))
            {
                var a = await h.Join("Ana");
                Assert.Equal(1, a.WorldLogin);
                Assert.True(h.WaitUntil(() => a.Construction.Count > 0));
                Assert.NotEmpty(a.Welcome.events);
                for (int i = 0; i < 6; i++)
                {
                    var x = await h.Join("Vizitator" + i);
                    h.Leave(x, 1);
                }
                var fresh = await h.Join("Bogdan");
                Assert.Equal(8, fresh.WorldLogin);
                Assert.True(h.WaitUntil(() => fresh.Construction.Count > 0));
                string Key(List<NewBuildingRecord> l) => string.Join(";", l.OrderBy(r => r.plotId).Select(r => $"{r.plotId}:{r.stage}:{r.completedLogin}:{r.project}"));
                Assert.True(h.WaitUntil(() => Key(a.Construction) == Key(fresh.Construction)), "the long-connected client drifted from the server");
                Assert.Contains(a.Construction, r => r.stage >= 3);
                foreach (var r in fresh.Construction) Assert.Contains(_city.plots, p => p.id == r.plotId);

                // Returning players get news of what was built while they were away.
                var again = await h.Join("Vizitator0");
                Assert.NotEmpty(again.Welcome.events);
            }
        }

        [Fact]
        public async Task CooldownLimitsConstructionTicks()
        {
            using (var h = new Harness(_city, null, c => c.constructionCooldownSeconds = 600f))
            {
                var a = await h.Join("Ana");
                var b = await h.Join("Bogdan");
                Assert.Equal(1, a.WorldLogin);
                Assert.Equal(1, b.WorldLogin);
            }
        }

        [Fact]
        public async Task DarkContentStaysOptional()
        {
            using (var h = new Harness(_city, null, c => c.darkContent = true))
            {
                var crook = await h.Join("Marius", dark: true);
                var civil = await h.Join("Elena", dark: false);
                var cop = await h.Join("Radu", dark: true);
                Assert.True(crook.Dark);
                Assert.False(civil.Dark);

                cop.TakeCourse(Qualifications.PoliceAcademy);
                Assert.True(h.WaitUntil(() => cop.Profile.qualifications.Contains(Qualifications.PoliceAcademy)));
                cop.Hire("police");
                Assert.True(h.WaitUntil(() => cop.Profile.Jobs().employer == "police"));
                Assert.True(h.WaitUntil(() => crook.Players.TryGetValue(cop.MyId, out var p) && p.info.job == "police"));

                var copAlerts = new List<CrimeAlertMsg>();
                var civilAlerts = new List<CrimeAlertMsg>();
                cop.CrimeAlert += m => copAlerts.Add(m);
                civil.CrimeAlert += m => civilAlerts.Add(m);
                crook.ReportCrime(new CrimeMsg { type = CrimeType.KioskRobbery, pos = new V2(500, 700), success = true, witnessed = true, payout = 1000000 });
                Assert.True(h.WaitUntil(() => crook.Profile.wanted > 0));
                var def = CrimeCatalog.Get(CrimeType.KioskRobbery);
                Assert.True(crook.Profile.cash <= 500 + def.payMax, "payouts are capped by the server");
                Assert.True(h.WaitUntil(() => copAlerts.Count == 1));
                Assert.Equal(crook.MyId, copAlerts[0].playerId);
                h.Settle();
                Assert.Empty(civilAlerts);

                // Everyone sees where the crook is, only dark players see the stars.
                crook.SendState(State(500f, 700f), true);
                cop.SendState(State(503f, 702f), true);
                civil.SendState(State(520f, 700f), true);
                Assert.True(h.WaitUntil(() => cop.Players[crook.MyId].latest.wanted > 0 && civil.Players[crook.MyId].hasState));
                Assert.Equal(0, civil.Players[crook.MyId].latest.wanted);

                // Civilians can't arrest; a police officer close by can.
                var notices = new List<NoticeMsg>();
                crook.NoticeReceived += n => notices.Add(n);
                civil.Arrest(crook.MyId);
                h.Settle();
                Assert.True(crook.Profile.wanted > 0);
                long copBank = cop.Profile.bank;
                cop.Arrest(crook.MyId);
                Assert.True(h.WaitUntil(() => notices.Any(n => n.level == NoticeLevel.Arrested) && crook.Profile.wanted == 0));
                Assert.True(h.WaitUntil(() => cop.Profile.bank > copBank));
                Assert.True(h.WaitUntil(() => crook.News.Any(n => n.category == NewsCategory.Crime)));
                Assert.DoesNotContain(civil.News, n => n.darkOnly);
            }
        }

        [Fact]
        public async Task ServerIgnoresDarkMessagesWhenDarkContentIsOff()
        {
            using (var h = new Harness(_city))
            {
                var a = await h.Join("Marius", dark: true);
                Assert.False(a.Dark);
                // Bypass the client's own check and talk to the server directly.
                using (var raw = new RawConnection(h.server.Port))
                {
                    raw.Send(MsgType.Hello, new HelloMsg { name = "Raw", token = Harness.TokenFor("Raw"), dark = true }.Write);
                    var welcome = WelcomeMsg.Read(new NetReader(raw.Expect(MsgType.Welcome)));
                    Assert.False(welcome.dark);
                    raw.Send(MsgType.Crime, new CrimeMsg { type = CrimeType.Pickpocket, success = true, witnessed = true, payout = 50 }.Write);
                    var notice = NoticeMsg.Read(new NetReader(raw.Expect(MsgType.Notice)));
                    Assert.Contains("Dark content", notice.text.en);
                    raw.Send(MsgType.Purchase, w => w.Str("marfa_iarba", 64).I32(1));
                    h.Settle(200);
                    Assert.DoesNotContain(raw.Drain(), m => m.type == MsgType.Profile);
                }
            }
        }

        [Fact]
        public async Task BrokenClientsAreDisconnectedWithoutHarm()
        {
            using (var h = new Harness(_city))
            {
                using (var raw = new RawConnection(h.server.Port))
                {
                    raw.Send(MsgType.Chat, w => w.Str("hi before hello", 64));
                    Assert.True(raw.WaitClosed());
                }
                using (var raw = new RawConnection(h.server.Port))
                {
                    raw.SendBytes(new byte[] { 0xFF, 0xFF, 0xFF, 0x7F, 1, 2, 3 });
                    Assert.True(raw.WaitClosed());
                }
                using (var raw = new RawConnection(h.server.Port))
                {
                    raw.Send(MsgType.Hello, w => w.I32(Protocol.Version).U16(60000));
                    Assert.True(raw.WaitClosed());
                }
                using (var raw = new RawConnection(h.server.Port))
                {
                    raw.Send(MsgType.Hello, new HelloMsg { name = "Spammer", token = Harness.TokenFor("Spammer") }.Write);
                    raw.Expect(MsgType.Welcome);
                    var junk = new PlayerStateMsg { pos = new V3(1e5f, 0, 0), vehicle = "" };
                    raw.Send(MsgType.State, w => junk.Write(w, false));
                    raw.Send((MsgType)200, w => w.I32(1));
                    Assert.True(raw.WaitClosed());
                }
                var a = await h.Join("Ana");
                Assert.True(a.IsConnected);
                Assert.True(h.WaitUntil(() => h.server.OnlineCount == 1));
            }
        }
    }

    /// <summary>A bare protocol connection for testing how the server treats misbehaving clients.</summary>
    sealed class RawConnection : IDisposable
    {
        readonly FramedConnection _net;

        public RawConnection(int port)
        {
            var tcp = new TcpClient();
            tcp.Connect(IPAddress.Loopback, port);
            _net = new FramedConnection(tcp);
            _net.Start();
        }

        public void Send(MsgType type, Action<NetWriter> write)
        {
            var w = new NetWriter();
            write(w);
            _net.Send(Protocol.Frame(type, w));
        }

        public void SendBytes(byte[] b) => _net.Send(b);

        public byte[] Expect(MsgType type, int timeoutMs = 5000)
        {
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < timeoutMs)
            {
                while (_net.Incoming.TryDequeue(out var m))
                    if (m.type == type) return m.payload;
                Thread.Sleep(5);
            }
            throw new TimeoutException("no " + type);
        }

        public List<(MsgType type, byte[] payload)> Drain()
        {
            var l = new List<(MsgType, byte[])>();
            while (_net.Incoming.TryDequeue(out var m)) l.Add(m);
            return l;
        }

        public bool WaitClosed(int timeoutMs = 5000)
        {
            var sw = Stopwatch.StartNew();
            while (!_net.Closed && sw.ElapsedMilliseconds < timeoutMs) Thread.Sleep(5);
            return _net.Closed;
        }

        public void Dispose() => _net.Close("test done");
    }
}
