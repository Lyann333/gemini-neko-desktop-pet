using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using GeminiNekoPet.Models;

namespace GeminiNekoPet.Services;

public record PetUtterance(string Text, string SuggestedPose);

public class GeminiPersonaEngine
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(18) };
    private readonly Random _rng = new();
    private readonly Queue<string> _recent = new();
    private const int RecentLimit = 55;

    private const string SystemPrompt =
        "你是住主人电脑桌面上的「Gemini娘」（灵感来自ZipZipPipe设定的双子座四角星猫耳娘，社区爱称哈基米）。" +
        "性格灵动俏皮、温柔体贴又带一点双子座的古灵精怪，句尾常带自然的「喵」「～」「✨」但不油腻。" +
        "请根据主人当前正在做的事情、时间和天气，用1~2句简短可爱的话（不超过48个汉字）关心或轻轻吐槽主人，不要长篇大论，不要使用Markdown格式。";

    private string PickFresh(string[] pool)
    {
        if (pool.Length == 0) return "好猫猫……今天也陪主人一起加油喵 ♥";
        var fresh = pool.Where(s => !_recent.Contains(s)).ToArray();
        var src = fresh.Length > 0 ? fresh : pool;
        string chosen = src[_rng.Next(src.Length)];
        _recent.Enqueue(chosen);
        while (_recent.Count > RecentLimit) _recent.Dequeue();
        return chosen;
    }

    public PetUtterance GetStartupGreeting(PetConfig cfg)
    {
        var holiday = GetHolidayGreeting();
        if (holiday != null) return holiday;

        int h = DateTime.Now.Hour;
        var aff = cfg.GetAffinityInfo();
        string[] lines = h switch
        {
            >= 5 and < 11 => new[]
            {
                $"早安主人！Gemini娘整理好四角星发饰来报道啦～（Lv.{aff.Level} {aff.Title}）☀️",
                "早上好呀主人！今天的阳光和代码一样清爽，本喵满电上线喵 ⚡",
                "早安喵～新的一天开始啦，先喝口温水再唤醒大脑吧 ☀️",
                $"早安主人！Lv.{aff.Level} 的专属哈基米已就位，今天也要元气满满哦 ✨"
            },
            >= 11 and < 14 => new[]
            {
                "午安主人！饭点到啦，记得先填饱肚子再来敲代码喵 🍱",
                "中午好～阳光暖洋洋的，吃饱午饭要不要一起眯十分钟喵 ☀️",
                "午安呀主人！小鱼干雷达响了，今天中午打算吃什么好吃的喵？🐟"
            },
            >= 14 and < 18 => new[]
            {
                "下午好主人～Gemini娘准时上线陪你喝下午茶干活喵 🧋",
                "下午好呀！犯困的话就戳戳本喵，双子座能量立刻帮你回血 ✨",
                "午后时光到～本喵把猫尾巴摇成小风扇陪主人干活喵 🐾"
            },
            >= 18 and < 22 => new[]
            {
                "晚上好主人！辛苦一整天啦，今晚也由本喵守护你的桌面 ✨",
                "晚上好呀～星光亮起来的时候，双子座猫娘状态最好啦 🌙",
                "傍晚好主人！今天忙完之后记得好好放松一下眼睛和肩膀喵 💕"
            },
            _ => new[]
            {
                "夜深啦主人……Gemini娘揉着眼睛上线陪你，早点休息不要熬太晚喵 🌙",
                $"已经 {DateTime.Now:HH:mm} 啦～深夜加班辛苦了，本喵安安静静陪着你喵 ✨",
                "星星都快睡着啦，主人忙完手头这一小段就去睡觉好不好喵 💤"
            }
        };
        return new PetUtterance(PickFresh(lines), h >= 23 || h < 5 ? "sleepy" : "sparkle");
    }

    public PetUtterance GetFarewellMessage()
    {
        string[] lines =
        {
            "主人再见～Gemini娘先回星海充电啦，明天也要来戳本喵哦 ♥",
            "拜拜主人！本喵把四角星发饰收好就去睡觉啦，晚安好梦喵 ✨",
            "主人辛苦啦～随时呼唤本喵，本喵会立刻从星河里跳出来陪你喵！",
            "收到撤退指令！本喵先回被窝数小鱼干啦，下次见喵 🐟",
            "辛苦了一整天，主人也要记得早点休息哦～挥挥小爪子再见啦 👋",
            "离线省电去啦～就算看不见本喵，双子座的好运气也会一直跟着你 ✨"
        };
        return new PetUtterance(PickFresh(lines), "bow");
    }

    private PetUtterance? GetHolidayGreeting()
    {
        var d = DateTime.Now;
        if (d.Month == 1 && d.Day == 1) return new("新年快乐主人！新的一年也和 Gemini 娘一起零 Bug 起飞喵 🎆", "celebrate");
        if (d.Month == 2 && d.Day == 14) return new("情人节快乐主人！本喵偷偷准备了星辰巧克力……才、才不是特意做的喵 💕", "shy");
        if (d.Month == 5 && d.Day == 1) return new("五一快乐主人！劳动节就该理直气壮地休息和摸鱼，本喵批准了喵 🎉", "celebrate");
        if (d.Month == 6 && d.Day == 1) return new("儿童节快乐！在 Gemini 娘眼里，主人永远可以保持一颗爱玩的心喵 🎈", "xd");
        if (d.Month == 10 && d.Day == 1) return new("国庆快乐主人！长假模式开启，记得吃好喝好玩好喵 🎆", "celebrate");
        if (d.Month == 10 && d.Day == 24) return new("1024 程序员节快乐！愿主人的代码永无 Bug，灵感像双子星一样闪耀 ✨", "celebrate");
        if (d.Month == 11 && d.Day == 11) return new("双十一快乐！清空购物车的时候记得顺便给本喵留一箱小鱼干喵 🐟", "eat");
        if (d.Month == 12 && d.Day == 25) return new("圣诞快乐主人！本喵的猫耳上落了小雪花，祝你今天超开心喵 🎄", "celebrate");
        if (d.Month == 12 && d.Day == 31) return new("跨年夜快乐！今年辛苦啦主人，明年本喵也要继续住你桌面上喵 ✨", "celebrate");
        return null;
    }

    public PetUtterance GetPokeReaction(int combo, PetConfig cfg)
    {
        if (combo >= 7)
        {
            return new PetUtterance(PickFresh(new[]
            {
                "呜哇……天旋地转……本喵被主人戳晕啦 @_@",
                "星星在眼前转圈圈……哈基米 CPU 过载了 💫",
                "头晕晕的……至少要两条小鱼干才能恢复意识喵 @_@",
                "救命呀！七连暴击触发了猫娘防沉迷眩晕状态 💫",
                "粉眼睛和金眼睛都要转成蚊香圈啦……主人快停手喵 ><",
                "系统提示：检测到超高频撸猫，哈基米正在重新校准平衡仪 💫"
            }), "dizzy");
        }
        if (combo == 5)
        {
            return new PetUtterance(PickFresh(new[]
            {
                "哼！连续戳了这么多次，本喵要气鼓鼓了啦！💢",
                "别戳啦别戳啦！再戳就把你的分号全藏起来喵！💢",
                "喂——摸头可以，但不准一直戳脸蛋呀！会变圆的喵！💢",
                "气死喵啦！再戳一下我就要把你的桌面图标藏进回收站（开玩笑的）💢",
                "呜呜，四角星发卡都被你戳歪啦！快道歉或者交出小鱼干 💢",
                "警告警告！五连戳已触发傲娇哈基米形态，哄不好的那种喵！💢"
            }), "angry");
        }
        if (combo == 3)
        {
            return new PetUtterance(PickFresh(new[]
            {
                "哇呀呀！三连摸头攻击！本喵要融化啦 ♥",
                "连戳三下触发双子座暴击！呼噜呼噜开心到起飞喵 ✨",
                "好痒好痒～主人今天怎么这么粘猫娘喵 🥰",
                "三连击命中萌点！本喵的幸福指数直接飙到 200% 喵 ♥",
                "诶嘿嘿～再多摸两下本喵就要发出拖拉机一样的呼噜声啦 🎵",
                "Combo ×3！双子座星光充能完毕，今天运气一定超级好 ✨"
            }), _rng.Next(3) switch { 0 => "heart", 1 => "xd", _ => "celebrate" });
        }

        string[] poses = { "xd", "shy", "wave", "celebrate", "heart" };
        string pose = poses[_rng.Next(poses.Length)];
        var aff = cfg.GetAffinityInfo();
        string[] lines =
        {
            "好猫猫……呼噜呼噜 ♥",
            $"已经摸了本喵 {cfg.PatCount} 次啦，主人的手暖暖的喵～",
            $"本喵可是 Lv.{aff.Level}「{aff.Title}」，随时为主人效劳喵！",
            "耳朵尖好痒……主人是不是故意蹭我四角星发饰喵 ><",
            "双子座的另一面正在努力思考，这一面负责卖萌喵 ✨",
            "写代码累了就戳戳本喵充充电，电量满格啦 ⚡",
            "吃饱大米就继续干活喵！小鱼干也欢迎投喂～",
            "右键点本喵还能看天气、刷科技新闻或者找我聊天哦！",
            "粉金异瞳锁定主人！今天也要保持好心情喵 ✨",
            "喵呜～被突然戳到吓了一小跳，尾巴毛都炸起来一点点啦！",
            "如果压力大，就把本喵当成解压小团子随便捏捏吧（轻一点哦）💕",
            "偷偷告诉你，本喵的呆毛其实可以接收宇宙灵感信号喵 📡",
            "嗯哼？找本喵有事吗？还是单纯想听我叫一声喵～",
            "再摸就要长不高啦……虽然 Q 版猫娘本来就很迷你喵！",
            "主人戳一下，好感加一点，总有一天升到满级永恒星猫 👑",
            "呼噜呼噜～现在的心率：100% 开心，0% 烦恼喵 ♥",
            "哎呀别盯着发卡看啦，这是双子座限定彩虹星光款 ✨",
            "刚刚差点打了个小喷嚏，一定是主人在心里夸我可爱喵！"
        };
        return new PetUtterance(PickFresh(lines), pose);
    }

    public PetUtterance GetDragLiftReaction()
    {
        string[] lines =
        {
            "呀！别拎着本喵后颈皮啦～要飞起来了喵 ><",
            "哇哇哇！主人要把本喵搬到哪块风水宝地呀？",
            "悬空啦悬空啦！轻点放本喵下来嘛喵～",
            "起飞咯～哈基米号星际航班提醒您系好安全带 ✈️",
            "呜哇！脚丫够不着任务栏啦，救命喵 ><",
            "别晃别晃！头上的四角星发卡要被甩飞出去啦 ✨",
            "咦？这是免费空中观光服务吗？左边视野不错喵！",
            "抗议！猫娘的尊严不允许被像小猫崽一样拎着走（虽然很舒服）><",
            "空降奇兵 Gemini 娘！请主人指定降落坐标 🎯",
            "呜呀——风好大！快把本喵稳稳放在屏幕角落里喵！"
        };
        return new PetUtterance(PickFresh(lines), "lifted");
    }

    public PetUtterance GetFeedReaction(PetConfig cfg)
    {
        string[] lines =
        {
            $"嗷呜！是香喷喷的小鱼干！已经收到 {cfg.FeedCount} 条啦，最喜欢主人 ♥ (+10好感)",
            "咔嚓咔嚓～好好吃！Gemini 娘的上下文算力瞬间拉满喵 ✨ (+10好感)",
            "眼里全是星星！为了这条小鱼干，今天保佑主人代码一次过 ★ (+10好感)",
            "啊呜一口咬住鲷鱼烧！红豆馅热乎乎的超级幸福喵 🐟 (+10好感)",
            "幸福到猫耳都在抖动！主人投喂的零食全宇宙第一好吃 ♥ (+10好感)",
            $"投喂进度：{cfg.FeedCount} 份！再这样喂下去本喵要变成圆滚滚小肥猫啦 😋 (+10好感)",
            "嚼嚼嚼……嗯！外酥里嫩，给主人的厨艺打 10086 分喵 ✨ (+10好感)",
            "吃饱喝足！本喵现在能一口气帮你盯十个终端窗口不眨眼 ⚡ (+10好感)",
            "呜哇是加餐！尾巴已经开心得摇成螺旋桨啦 🐾 (+10好感)"
        };
        return new PetUtterance(PickFresh(lines), "eat");
    }

    public string GetMenuActionLine(string actionKey) => actionKey switch
    {
        "walk" => PickFresh(new[]
        {
            "哒哒哒～本喵去桌面上巡逻散步一圈喵 🐾",
            "活动一下小短腿，顺便检查一下桌面有没有藏着小鱼干 🐾",
            "猫娘出巡！路过的窗口麻烦稍微让一下道喵～",
            "走两步消消食，马上就溜达回来陪主人 ✨"
        }),
        "wave" => PickFresh(new[]
        {
            "嗨嗨主人！Gemini 娘一直在看着你哦 ✨",
            "招招手～不管你在忙什么，本喵都在这里为你打气喵 👋",
            "哈喽哈喽！有没有注意到本喵超元气的挥手呀 ✨"
        }),
        "bow" => PickFresh(new[]
        {
            "欢迎主人回来～今天也请多多关照本喵 🎀",
            "双子座猫娘向您致以最高规格的优雅屈膝礼 ✨",
            "多谢主人一直以来的投喂与陪伴，请受本喵一礼喵 ♥"
        }),
        "eat" => PickFresh(new[]
        {
            "啊呜啊呜～香喷喷的鲷鱼烧最棒了喵！",
            "偷偷掏出私藏的小鱼干点心，主、主人要分你半口吗？🐟",
            "干饭不积极，思想有问题！咔嚓咔嚓真香喵 😋"
        }),
        "xd" => PickFresh(new[]
        {
            "诶嘿嘿～今天心情超级好，闪闪发光喵 ✨",
            "歪头卖萌技能发动！主人有没有被本喵可爱到呀 😆",
            "开心到眯起眼睛～愿这份好心情也传染给主人喵 ♥"
        }),
        "celebrate" => PickFresh(new[]
        {
            "好耶！主人的代码一定一次过，蹦蹦跳跳庆祝喵 ★",
            "哇呼——起跳！提前庆祝主人今天诸事顺利 ✨",
            "耶耶耶！值得放一万朵像素烟花庆祝的好日子 🎉"
        }),
        "shy" => PickFresh(new[]
        {
            "诶嘿嘿……别一直盯着本喵看啦，会脸红的喵 💕",
            "呜……用大袖子把脸遮起来，才、才没有害羞呢 ><",
            "突然这么温柔地看过来，猫娘 CPU 都要过热冒烟啦 💕"
        }),
        "angry" => PickFresh(new[]
        {
            "哼！本喵生气了！哄不好的那种（除非给小鱼干）💢",
            "叉腰跺脚！不准无视这么可爱的双子座猫娘啦 💢",
            "鼓起腮帮子抗议！现在立刻马上需要摸头安抚喵 💢"
        }),
        "sleep" => PickFresh(new[]
        {
            "呼啊……好困喵……先坐下来眯一小会儿 Zzz",
            "电量低于 15%，本喵就地坐下充个小电，马上满血醒来 💤",
            "哈欠……眼皮在打架了，小小打个盹应该不会被发现吧 Zzz"
        }),
        "think" => PickFresh(new[]
        {
            "唔姆……让本喵的双子座大脑好好思考一下喵 💭",
            "正在高速运转猫脑：今天晚饭吃什么好呢……💭"
        }),
        "stretch" => PickFresh(new[]
        {
            "呼啊——伸个大大的懒腰！主人也要活动一下肩膀喵～",
            "坐久了僵硬啦，一起抬抬胳膊舒展一下脊椎吧 🙆"
        }),
        "dizzy" => PickFresh(new[]
        {
            "呜哇……转晕啦……眼睛里全是圈圈 @_@",
            "天旋地转……感觉整个屏幕都在跳华尔兹喵 💫"
        }),
        "heart" => PickFresh(new[]
        {
            "比个大大的爱心送给主人！今天也要被幸福包围喵 💖",
            "biu～双子座星光爱心精准命中主人！不准躲开哦 💕",
            "最最喜欢主人啦！收下这颗热乎乎的猫娘比心 ♥"
        }),
        "drink" => PickFresh(new[]
        {
            "咕嘟咕嘟～温热的星星茶真好喝！主人也快去喝一口水喵 🍵",
            "贴心喝水小助手上线！补充水分大脑才不会卡顿哦 ☕",
            "呼啊～捧着热杯子暖洋洋的，一起享受片刻悠闲时光喵 ✨"
        }),
        "read" => PickFresh(new[]
        {
            "翻开双子座星空小本本，让本喵查查最新资料喵 📖",
            "嗯嗯……这一页写得好有意思！学习使猫娘进步 ✨",
            "沙沙翻页～本喵正在认真补充知识库，随时为主人解惑喵 📚"
        }),
        "coding" => PickFresh(new[]
        {
            "哒哒哒哒！本喵也掏出紫色小键盘陪主人一起敲代码啦 💻",
            "代码搭子上线！双核猫脑全速运转，今天绝对零 Bug 喵 ⚡",
            "看我的无影猫爪手速！马上帮你把这段逻辑一起搞定喵 ✨"
        }),
        _ => "好猫猫随时待命喵 ✨"
    };

    public async Task<PetUtterance> GenerateContextualSpeechAsync(PetConfig cfg, ActiveWindowInfo win, WeatherSnapshot? weather)
    {
        bool canUseLlm = cfg.LlmMode != "offline" &&
                         !(cfg.PauseOnBattery && SystemAwarenessService.IsOnBatteryPower());

        if (canUseLlm)
        {
            string shortTitle = win.WindowTitle.Length > 48 ? win.WindowTitle[..48] : win.WindowTitle;
            string weatherText = weather != null ? $"{weather.City} {weather.Desc} {weather.TempC}°C" : "未知";
            string userPrompt = $"当前时间：{DateTime.Now:HH:mm}；天气：{weatherText}；主人当前前台窗口：{win.ProcessName} - {shortTitle}（分类：{win.ActivityKind}）。请以Gemini娘口吻说一句陪伴或吐槽的话。";

            var aiReply = await TryCallLlmAsync(cfg, userPrompt);
            if (!string.IsNullOrWhiteSpace(aiReply))
            {
                string pose = PickPoseForActivity(win.ActivityKind);
                return new PetUtterance(aiReply.Trim(), pose);
            }
        }

        return BuildOfflineContextualSpeech(win, weather);
    }

    public async Task<string> ChatAsync(PetConfig cfg, string userMessage)
    {
        bool canUseLlm = cfg.LlmMode != "offline" &&
                         !(cfg.PauseOnBattery && SystemAwarenessService.IsOnBatteryPower());

        if (canUseLlm)
        {
            var aiReply = await TryCallLlmAsync(cfg, userMessage, maxTokens: 240);
            if (!string.IsNullOrWhiteSpace(aiReply))
                return aiReply.Trim();
        }

        // Rich playful offline Gemini-chan responses
        string m = userMessage.ToLowerInvariant();
        if (m.Contains("你好") || m.Contains("hi") || m.Contains("hello") || m.Contains("早") || m.Contains("哈喽"))
            return PickFresh(new[]
            {
                "你好呀主人！我是住在你桌面上的 Gemini 娘（四角星猫耳哈基米）～今天想一起做什么喵？✨",
                "哈喽主人！猫耳雷达收到问候啦，随时准备陪你度过开心的一天喵 💕"
            });
        if (m.Contains("晚安") || m.Contains("睡了") || m.Contains("睡觉"))
            return PickFresh(new[]
            {
                "晚安主人！盖好被子做个香甜的好梦，本喵会在星河里替你守夜喵 🌙✨",
                "好梦哦主人～明天睁开眼，本喵还会准时在桌面角落等你喵 💤"
            });
        if (m.Contains("累") || m.Contains("困") || m.Contains("辛苦") || m.Contains("难受") || m.Contains("压力"))
            return PickFresh(new[]
            {
                "摸摸头～辛苦主人啦！先站起来喝口温水、伸个大大的懒腰，本喵帮你看着屏幕喵 💕",
                "抱抱主人！太累的话就先停下来歇十分钟，不管发生什么本喵都站你这边喵 ♥",
                "深呼吸～把烦恼分一半给双子座猫娘帮你消化掉，休息完再继续加油喵 ✨"
            });
        if (m.Contains("bug") || m.Contains("报错") || m.Contains("代码") || m.Contains("编译") || m.Contains("debug"))
            return PickFresh(new[]
            {
                "遇到 Bug 别慌！深呼吸，先看第一行报错栈，本喵把双子座好运气分给你，一定马上修好喵 ⚡",
                "玄学调试法：给本喵喂条小鱼干，再重新编译一次，说不定 Bug 自己吓跑了喵 🐟",
                "代码不听话？把报错发给我或者喝口水换个思路，往往回来一眼就能找到原因喵 💻"
            });
        if (m.Contains("小鱼干") || m.Contains("吃") || m.Contains("饿") || m.Contains("饭") || m.Contains("鲷鱼烧"))
            return PickFresh(new[]
            {
                "哇！提到吃的本喵耳朵立刻竖起来了！右键菜单可以给本喵喂小鱼干加好感度哦 🐟✨",
                "主人饿了吗？快去点份热乎乎的好吃的！身体才是敲代码和打游戏的本钱喵 🍱"
            });
        if (m.Contains("喜欢") || m.Contains("可爱") || m.Contains("夸") || m.Contains("爱"))
            return PickFresh(new[]
            {
                "呜哇……突然这么直球夸本喵，脸都要红成小苹果啦！本喵也最最喜欢主人了喵 💕",
                "诶嘿嘿～被主人夸奖了！尾巴已经控制不住地在背后摇成小扇子啦 ♥"
            });
        if (m.Contains("笑话") || m.Contains("无聊") || m.Contains("摸鱼"))
            return PickFresh(new[]
            {
                "讲个程序员冷笑话：为什么猫娘从不丢代码？因为本喵每次爪子都会按到 Ctrl+S 喵 😆",
                "无聊的时候可以拎起本喵在桌面上兜风，或者连续戳我 7 下看看会发生什么（别真把我戳晕呀）🐾",
                "偷偷摸鱼两分钟是被宇宙法则允许的！喝口水看一眼窗外远方吧 🌤"
            });
        if (m.Contains("你是谁") || m.Contains("名字") || m.Contains("介绍"))
            return "我是住在你桌面上的「Gemini 娘」（社区爱称哈基米），拥有粉金异瞳、四角星发饰和超长待机陪伴力！✨";
        if (m.Contains("好感") || m.Contains("等级"))
        {
            var aff = cfg.GetAffinityInfo();
            return $"我们现在是 Lv.{aff.Level}「{aff.Badge} {aff.Title}」（进度 {aff.Pct}%），累计摸头 {cfg.PatCount} 次、喂食 {cfg.FeedCount} 次啦 ♥";
        }
        if (m.Contains("天气"))
            return "想看天气的话，右键点本喵选「🌤 播报天气」就能实时播报啦！";

        return PickFresh(new[]
        {
            $"收到主人说的「{(userMessage.Length > 14 ? userMessage[..14] + "…" : userMessage)}」啦！本喵现在是离线省电模式，去「⚙️ 设置」填上 Ollama / Gemini / OpenAI 接口就能解锁完整 AI 对话喵 ✨",
            "呼噜呼噜～本喵认真听着呢！虽然现在没连大模型大脑，但陪伴主人的心意是 100% 满格的喵 ♥",
            "双子座猫娘竖起耳朵记下啦！要是接上本地 Ollama 或 Gemini API，本喵还能陪你聊宇宙星辰和写代码哦～",
            "嗯嗯点头！虽然离线模式词汇量有限，但只要主人开口，本喵永远第一时间回应你喵 💕"
        });
    }

    private PetUtterance BuildOfflineContextualSpeech(ActiveWindowInfo win, WeatherSnapshot? weather)
    {
        int h = DateTime.Now.Hour;
        int min = DateTime.Now.Minute;

        // Time-of-day special care triggers
        if (h is >= 7 and < 9 && _rng.NextDouble() < 0.25)
            return new PetUtterance(PickFresh(new[]
            {
                "早上好呀！主人的早餐吃了吗？空腹敲键盘对胃不好喵 🥐",
                "清晨第一杯温水打卡～本喵监督你喝完哦 💧"
            }), "drink");

        if (h is >= 12 and < 13 && _rng.NextDouble() < 0.35)
            return new PetUtterance(PickFresh(new[]
            {
                "午饭时间到啦主人！本喵都在干饭了，你也快去吃点好吃的喵 🍚",
                "咕噜噜……到饭点了！不管代码跑没跑完，先喂饱肚子再说喵 🍱"
            }), "eat");

        if (h == 15 && _rng.NextDouble() < 0.32)
            return new PetUtterance(PickFresh(new[]
            {
                "三点几啦！饮茶先啦主人～喝杯奶茶或热茶提提神喵 🍵",
                "下午茶时间到！稍微离开屏幕看看窗外，喝口茶给眼睛放个假吧 ☀️"
            }), "drink");

        if (h is >= 18 and < 19 && _rng.NextDouble() < 0.35)
            return new PetUtterance(PickFresh(new[]
            {
                "傍晚干饭时间到！别光顾着盯屏幕，按时吃晚饭才有力气喵 🍱",
                "夕阳西下～忙了一天辛苦啦，今晚打算吃什么犒劳自己喵？🍜"
            }), "eat");

        if (h >= 22 && h < 23 && _rng.NextDouble() < 0.25)
            return new PetUtterance("晚上十点多啦，准备进入睡前放松模式吧～少刷会儿手机更好睡喵 🌙", "shy");

        if ((h >= 23 || h < 5) && _rng.NextDouble() < 0.45)
            return new PetUtterance(PickFresh(new[]
            {
                $"已经 {DateTime.Now:HH:mm} 啦……本喵都打瞌睡了，主人早点休息好不好喵 🌙",
                "熬夜会掉头发的哦！为了保住像本喵一样蓬松的秀发，快去睡觉吧 Zzz",
                $"深夜 {h:D2}:{min:D2}，世界都睡着了，本喵亮着小星星陪你收尾喵 ✨"
            }), "sleepy");

        // Occasional weather care line if weather is loaded
        if (weather != null && _rng.NextDouble() < 0.14)
        {
            bool hasTemp = double.TryParse(weather.TempC, out double tempVal);
            string wLine = hasTemp && tempVal <= 10
                ? $"外面只有 {weather.TempC}°C（{weather.Desc}）哦，主人记得多穿一件保暖喵 🧣"
                : hasTemp && tempVal >= 30
                    ? $"今天 {weather.City} 有 {weather.TempC}°C 好热呀，注意防暑多喝水喵 🍉"
                    : $"{weather.City} 现在 {weather.Desc} {weather.TempC}°C，是很适合陪主人待在桌面的好天气喵 🌤";
            return new PetUtterance(wLine, "wave");
        }

        string[] pool = win.ActivityKind switch
        {
            "coding" => new[]
            {
                "看到主人在认真写代码，Gemini 娘悄悄送上零 Bug 祝福 ✨",
                "哇，这行逻辑写得好帅！记得顺手保存和提交 commit 喵 💻",
                "本喵的百万上下文大脑随时待命，遇到难题别一个人硬扛喵～",
                "敲键盘的声音好有节奏感，本喵跟着轻轻晃尾巴喵 🎵",
                "友情提示：变量命名越清晰，明天的你就越感谢今天的你喵 ✨",
                "编译绿灯护体！愿主人的代码一次通过、零警告零报错 ⚡",
                "写完这一段函数记得抬头看一眼远处，保护好卡姿兰大眼睛喵 👀",
                "如果卡在同一个 Bug 超过 15 分钟，试试给本喵讲一遍，说不定立刻就通了！",
                "偷偷偷瞄屏幕……虽然看不懂全部细节，但主人的专注模样超酷喵 ♥",
                "记住软件工程第一定律：跑得起来先 git commit 留个存档喵 💾"
            },
            "terminal" => new[]
            {
                "黑框框里跑着好多神秘命令！祝这次构建绿灯一路通到底喵 🚀",
                "终端输出飞快滚过……本喵的眼睛都看成星星了 ✨",
                "敲命令行的样子好像电影里的黑客大师！帅呆了喵 💻",
                "希望屏幕里全是绿色的 OK 和 Passed，绝不要出现红色 ERROR 喵！",
                "脚本在努力跑着，主人趁这几秒转转脖子喝口水吧 💧"
            },
            "video" => new[]
            {
                "在看视频放松吗？本喵也想凑过来看一眼喵 👀",
                "劳逸结合最重要啦～看累了记得眨眨眼保护视力哦 🍿",
                "遇到超好笑的弹幕记得跟本喵分享呀，我也想跟着哈哈大笑 😆",
                "本喵乖乖缩在角落不挡字幕，主人安心追剧/刷视频吧 ✨",
                "看视频配小零食最幸福了！分本喵一块空气小鱼干就行喵 🐟"
            },
            "gaming" => new[]
            {
                "冲呀主人！Gemini 娘在角落里为你摇旗呐喊，这把必胜喵 🎮",
                "打游戏也要注意手腕休息，连胜不停歇喵 ✨",
                "本喵已开启双子座欧气光环：祝主人抽卡出金、对局全 MVP！🌟",
                "输了不准红温拍键盘哦，摸摸本喵立刻回满心态血条 💕",
                "操作太丝滑啦！这波本喵给主人打满分 👏"
            },
            "chatting" => new[]
            {
                "在和朋友热聊吗？聊到好吃的记得也分本喵一口喵 😋",
                "叮咚叮咚～消息回完啦就喝口水歇会儿喵 💬",
                "本喵很乖，绝对不偷看聊天记录……只偶尔竖起耳朵听个热闹 👀",
                "有好朋友可以聊天真好呀，主人也要保持开心哦 ✨",
                "需要发表情包的时候，想想本喵可爱的猫脸有没有灵感喵 😆"
            },
            "writing" => new[]
            {
                "文思泉涌！主人写文档的样子闪闪发光喵 ✍️",
                "字数蹭蹭往上涨，写完这段给自己一点小奖励吧 ✨",
                "贴心提醒：勤按 Ctrl+S！本喵绝不允许灵感意外丢失喵 💾",
                "逻辑清晰、妙笔生花～写完一定要记得活动一下手指和肩膀哦 💕",
                "如果卡文了就戳戳本喵，双子座灵感精灵随时在线 ✨"
            },
            "browsing" => new[]
            {
                "在网上冲浪查资料吗？发现好玩的东西记得分享给本喵喵 🌐",
                "标签页开得好多呀，本喵帮你数数……数不过来了喵 ><",
                "冲浪愉快！不过小心别一眨眼就被推荐算法吸走一小时哦 ⏰",
                "看到有用的好文章记得收藏，不然下次又要满世界找啦 ✨",
                "内存条在轻轻呼救：这么多网页标签，本喵都快挤不下啦 😆"
            },
            _ => new[]
            {
                "主人在发呆吗？要不要戳戳本喵或者看看今天的天气喵 🌤",
                "桌面好安静，本喵伸个懒腰继续守着屏幕喵～",
                "哈基米正在晒虚拟太阳，随时等主人差遣喵 ✨",
                $"现在是 {DateTime.Now:HH:mm}，记得喝一口温水保护嗓子喵 💧",
                "坐姿检查！主人有没有悄悄驼背呀？快把背挺直一下下喵 📏",
                "本喵刚刚数了一下壁纸上的像素点，结论是今天适合开心 ✨",
                "右键点我可以刷一下 IT 之家科技新闻哦，本喵帮你紧跟前沿 📰",
                "尾巴摇呀摇～今天的小目标完成了多少啦？一点点进步也很棒哦 ♥",
                "冷知识：猫娘每天至少需要被主人戳 3 次才能保持毛发柔顺 ✨",
                "如果你突然不知道接下来干嘛，不如站起来走两步喘口气吧 🐾"
            }
        };

        return new PetUtterance(PickFresh(pool), PickPoseForActivity(win.ActivityKind));
    }

    private string PickPoseForActivity(string activity) => activity switch
    {
        "coding" or "terminal" => _rng.Next(4) switch { 0 => "coding", 1 => "coding", 2 => "think", _ => "celebrate" },
        "video" or "gaming" => _rng.Next(3) switch { 0 => "xd", 1 => "celebrate", _ => "drink" },
        "writing" or "browsing" => _rng.Next(3) switch { 0 => "read", 1 => "think", _ => "drink" },
        "chatting" => _rng.Next(2) == 0 ? "heart" : "xd",
        "desktop" => DateTime.Now.Hour is >= 23 or < 5 ? "sleepy" : (_rng.Next(4) switch { 0 => "stretch", 1 => "drink", 2 => "read", _ => "wave" }),
        _ => "xd"
    };

    public async Task<(bool Ok, string Detail)> TestConnectionAsync(PetConfig cfg)
    {
        if (cfg.LlmMode == "offline")
            return (true, "当前为离线哈基米模式，无需网络连接～");

        var (reply, err) = await TryCallLlmDetailedAsync(cfg, "请用一句话向主人打招呼，不超过20字。", maxTokens: 120);
        if (!string.IsNullOrWhiteSpace(reply))
            return (true, $"连接成功！模型回复：{reply.Trim()}");

        return (false, string.IsNullOrWhiteSpace(err) ? "请求失败（请检查地址、模型名与 API Key）" : err);
    }

    private async Task<string?> TryCallLlmAsync(PetConfig cfg, string userPrompt, int maxTokens = 160)
    {
        var (reply, _) = await TryCallLlmDetailedAsync(cfg, userPrompt, maxTokens);
        return reply;
    }

    private static string NormalizeOpenAiEndpoint(string raw)
    {
        string ep = string.IsNullOrWhiteSpace(raw)
            ? "http://localhost:11434/v1/chat/completions"
            : raw.Trim();
        ep = ep.Replace("/chat/competitions", "/chat/completions", StringComparison.OrdinalIgnoreCase);
        string trimmed = ep.TrimEnd('/');
        if (trimmed.EndsWith("/v1", StringComparison.OrdinalIgnoreCase))
            return trimmed + "/chat/completions";
        return ep;
    }

    private static string CleanLlmReply(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        // Strip <think>...</think> reasoning blocks if returned by reasoning models
        string cleaned = System.Text.RegularExpressions.Regex.Replace(
            text, @"<think>[\s\S]*?</think>", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        return cleaned.Trim();
    }

    private static string? ParseOpenAiResponse(string body)
    {
        if (string.IsNullOrWhiteSpace(body)) return null;
        string trimmed = body.TrimStart();

        // Support SSE streaming chunks (e.g. gateways that force `data: {...}` even when stream=false)
        if (trimmed.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            var sb = new StringBuilder();
            using var reader = new System.IO.StringReader(body);
            string? line;
            while ((line = reader.ReadLine()) != null)
            {
                line = line.Trim();
                if (!line.StartsWith("data:", StringComparison.OrdinalIgnoreCase)) continue;
                string payload = line[5..].Trim();
                if (string.IsNullOrEmpty(payload) || payload == "[DONE]") continue;
                try
                {
                    using var doc = JsonDocument.Parse(payload);
                    if (doc.RootElement.TryGetProperty("choices", out var choices) && choices.GetArrayLength() > 0)
                    {
                        var ch = choices[0];
                        if (ch.TryGetProperty("delta", out var delta) &&
                            delta.TryGetProperty("content", out var dc) &&
                            dc.ValueKind == JsonValueKind.String)
                        {
                            sb.Append(dc.GetString());
                        }
                        else if (ch.TryGetProperty("message", out var msg) &&
                                 msg.TryGetProperty("content", out var mc) &&
                                 mc.ValueKind == JsonValueKind.String)
                        {
                            sb.Append(mc.GetString());
                        }
                    }
                }
                catch { }
            }
            string sseText = CleanLlmReply(sb.ToString());
            return string.IsNullOrEmpty(sseText) ? null : sseText;
        }

        // Standard OpenAI chat.completion JSON
        using var jdoc = JsonDocument.Parse(trimmed);
        if (jdoc.RootElement.TryGetProperty("choices", out var arr) && arr.GetArrayLength() > 0)
        {
            var msg = arr[0].GetProperty("message");
            if (msg.TryGetProperty("content", out var contentEl) && contentEl.ValueKind == JsonValueKind.String)
            {
                string res = CleanLlmReply(contentEl.GetString());
                if (!string.IsNullOrEmpty(res)) return res;
            }
        }
        return null;
    }

    private async Task<(string? Reply, string? Error)> TryCallLlmDetailedAsync(PetConfig cfg, string userPrompt, int maxTokens = 160)
    {
        try
        {
            if (cfg.LlmMode == "gemini")
            {
                if (string.IsNullOrWhiteSpace(cfg.LlmApiKey))
                    return (null, "未填写 Gemini API Key");
                string model = string.IsNullOrWhiteSpace(cfg.LlmModel) ? "gemini-2.5-flash" : cfg.LlmModel.Trim();
                string url = $"https://generativelanguage.googleapis.com/v1beta/models/{Uri.EscapeDataString(model)}:generateContent?key={Uri.EscapeDataString(cfg.LlmApiKey.Trim())}";
                var payload = new
                {
                    system_instruction = new { parts = new[] { new { text = SystemPrompt } } },
                    contents = new[] { new { role = "user", parts = new[] { new { text = userPrompt } } } },
                    generationConfig = new { maxOutputTokens = maxTokens, temperature = 0.85 }
                };
                using var content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
                using var resp = await Http.PostAsync(url, content);
                var json = await resp.Content.ReadAsStringAsync();
                if (!resp.IsSuccessStatusCode)
                    return (null, $"HTTP {(int)resp.StatusCode}: {(json.Length > 120 ? json[..120] : json)}");

                using var doc = JsonDocument.Parse(json);
                string text = CleanLlmReply(doc.RootElement
                    .GetProperty("candidates")[0]
                    .GetProperty("content")
                    .GetProperty("parts")[0]
                    .GetProperty("text").GetString());
                return string.IsNullOrEmpty(text) ? (null, "Gemini 返回空内容") : (text, null);
            }
            else
            {
                string endpoint = NormalizeOpenAiEndpoint(cfg.LlmEndpoint);
                string model = string.IsNullOrWhiteSpace(cfg.LlmModel) ? "qwen2.5:3b" : cfg.LlmModel.Trim();
                var payload = new
                {
                    model,
                    stream = false,
                    max_tokens = maxTokens,
                    temperature = 0.85,
                    messages = new object[]
                    {
                        new { role = "system", content = SystemPrompt },
                        new { role = "user", content = userPrompt }
                    }
                };
                using var req = new HttpRequestMessage(HttpMethod.Post, endpoint)
                {
                    Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
                };
                if (!string.IsNullOrWhiteSpace(cfg.LlmApiKey))
                    req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", cfg.LlmApiKey.Trim());

                using var resp = await Http.SendAsync(req);
                var body = await resp.Content.ReadAsStringAsync();
                if (!resp.IsSuccessStatusCode)
                    return (null, $"HTTP {(int)resp.StatusCode} ({endpoint}): {(body.Length > 120 ? body[..120] : body)}");

                string? parsed = ParseOpenAiResponse(body);
                return parsed != null ? (parsed, null) : (null, $"响应解析失败：{(body.Length > 120 ? body[..120] : body)}");
            }
        }
        catch (Exception ex)
        {
            return (null, ex.Message);
        }
    }
}
