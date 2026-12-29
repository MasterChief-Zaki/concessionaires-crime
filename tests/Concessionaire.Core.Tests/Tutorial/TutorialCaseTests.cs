using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Concessionaire.Core.Agents;
using Concessionaire.Core.Case;
using Concessionaire.Core.Investigation;
using Concessionaire.Core.Localization;
using Concessionaire.Core.Prologue;
using Concessionaire.Core.Seam;
using Concessionaire.Core.Tests.Agents;
using Concessionaire.Core.Tutorial;
using Xunit;

namespace Concessionaire.Core.Tests.Tutorial;

public sealed class TutorialCaseTests : IDisposable
{
    public static readonly TheoryData<string, string, string> LocalesAndKillers = Killers();

    public static readonly TheoryData<string, string> CasesAndLocales = CaseLocales();

    public static readonly TheoryData<string, string> CasesAndKillers = CaseKillers();

    public static readonly TheoryData<string> AllCases = new(TutorialContent.CaseIds);

    private readonly ManualSynchronizationContext _context = new();

    public void Dispose() => _context.Dispose();

    [Theory]
    [MemberData(nameof(CasesAndLocales))]
    public void Each_locale_loads_validates_and_compiles(string caseId, string locale)
    {
        var tutorial = TutorialContent.LoadCase(caseId, locale);

        Assert.Equal(locale, tutorial.Case.Locale);
        Assert.Equal("samir", tutorial.Case.KillerId);
        Assert.Equal(["gamal", "samir"], tutorial.Killers.Order(StringComparer.Ordinal));
        Assert.Empty(CaseValidator.Validate(tutorial.Case, tutorial.Template));
        Assert.Empty(tutorial.JudgeContent.Validate([tutorial.Case], tutorial.Killers, tutorial.Template));
        Assert.Empty(tutorial.Compiled.Agents);
        Assert.Equal(5, tutorial.Compiled.StaticNpcs.Count);
    }

    [Theory]
    [MemberData(nameof(AllCases))]
    public void Judge_holds_together_for_every_locale_at_once(string caseId)
    {
        var tutorial = TutorialContent.LoadCase(caseId, "en_GB");
        var cases = Locales.All.Select(l => TutorialContent.LoadCase(caseId, l.Code).Case).ToList();

        Assert.Empty(tutorial.JudgeContent.Validate(cases, tutorial.Killers, tutorial.Template));
        Assert.All(cases, c => Assert.Equal(cases[0].Ideas.Select(i => i.Id), c.Ideas.Select(i => i.Id)));
    }

    [Theory]
    [MemberData(nameof(AllCases))]
    public void Every_tutorial_line_has_every_locale(string caseId)
    {
        var tutorial = TutorialContent.LoadCase(caseId, "fr");

        Assert.Empty(tutorial.Text.Validate([]));
        Assert.Equal("Samir Dawoud", tutorial.Text.Resolve(TutorialCase.NameId("samir"), "fr"));
        Assert.Equal("سمير داود", tutorial.Text.Resolve(TutorialCase.NameId("samir"), "ar_EG"));
    }

    [Fact]
    public void Investigator_name_can_be_overridden()
    {
        var tutorial = TutorialContent.Load("en_GB", investigatorName: "  Hana  ");

        Assert.Equal("Hana", tutorial.Case.InvestigatorName);
    }

    [Fact]
    public void Unknown_locale_resolves_to_a_shipped_file()
    {
        var info = TutorialContent.GameDevelopment;

        Assert.Equal("tutorial/tutorial_case.fr.json", info.CasePath("fr_CA"));
        Assert.Equal("tutorial/tutorial_case.ar_EG.json", info.CasePath("ar"));
        Assert.Equal("tutorial/tutorial_case.en_GB.json", info.CasePath("de"));
        Assert.Equal("tutorial/npcs/nawal.json", info.DialoguePath("nawal"));
    }

    [Theory]
    [InlineData("en_GB", "game-loop", "Every frame it reads the player's controls, updates the state by the rules and draws the result, then loops again.", VerdictKind.Correct)]
    [InlineData("en_GB", "game-loop", "It reads the levers and moves the horses.", VerdictKind.Partial)]
    [InlineData("en_GB", "game-loop", "It plays once from start to finish, like a film.", VerdictKind.Misconception)]
    [InlineData("en_GB", "feedback", "The bell rings and the lamp flashes.", VerdictKind.Partial)]
    [InlineData("en_GB", "feedback", "Each hit needs an instant sound or light, otherwise the player can't tell it counted and gives up.", VerdictKind.Correct)]
    [InlineData("en_GB", "playtesting", "It was the guests' fault, they should learn the rules.", VerdictKind.Misconception)]
    [InlineData("fr", "difficulty-curve", "Il faut augmenter la difficulté peu à peu selon l'habileté du joueur, sinon il s'ennuie ou abandonne.", VerdictKind.Correct)]
    [InlineData("fr", "difficulty-curve", "Le troisième est progressif.", VerdictKind.Partial)]
    [InlineData("fr", "difficulty-curve", "Il faut mettre le plus dur d'abord.", VerdictKind.Misconception)]
    [InlineData("fr", "teaching-level", "Les lanternes guident les invités sans aucun panneau.", VerdictKind.Correct)]
    [InlineData("ar_EG", "teaching-level", "النور والعلامات بتوجّه اللاعب من غير ما حد يقوله.", VerdictKind.Correct)]
    [InlineData("ar_EG", "teaching-level", "النور حلو.", VerdictKind.Partial)]
    [InlineData("ar_EG", "playtesting", "لازم يتفرج على لاعبين حقيقيين ويغير اللعبة ويجربها تاني.", VerdictKind.Correct)]
    [InlineData("ar_EG", "playtesting", "لازم يراقب اللاعبين ويغيّر اللعبة ويجربها مرّة تانية", VerdictKind.Correct)]
    [InlineData("ar_EG", "playtesting", "العيب فيهم مش في اللعبة.", VerdictKind.Misconception)]
    [InlineData("ar_EG", "core-mechanic", "الفعل هو تحريك المراكب، والهدف الوصول لأسوان، والقاعدة ممنوع ترفع المركب، ومن غير القواعد الهدف سهل على الفاضي.", VerdictKind.Correct)]
    [InlineData("ar_EG", "core-mechanic", "الفعل هو تحريك المراكب، والهدف الوصول لأسوان، والقاعدة ممنوع ترفع المركب.", VerdictKind.Partial)]

    // Retelling the prop is not explaining it: its own nouns count for nothing required.
    [InlineData("en_GB", "game-loop", "The handle turns, the levers move the horses, and the lamp throws them on the glass.", VerdictKind.Partial)]
    [InlineData("en_GB", "core-mechanic", "Turning the sail card moves a boat to the harbour at Aswan, and boats may not be lifted.", VerdictKind.Partial)]
    [InlineData("ar_EG", "core-mechanic", "بتقلب بطاقة الشراع والمركب يتحرك لحد ميناء أسوان، وممنوع يترفع.", VerdictKind.Partial)]
    [InlineData("fr", "core-mechanic", "On retourne la carte de voile pour avancer le bateau jusqu'au port d'Assouan, sans jamais le soulever.", VerdictKind.Partial)]
    [InlineData("en_GB", "core-mechanic", "The action is what the player repeats, the goal gives it a purpose, and a rule makes that goal a challenge; each needs the others.", VerdictKind.Correct)]

    // Short Arabic stems match only as whole words: بالفعل is "indeed", مشكلة is "problem".
    [InlineData("ar_EG", "core-mechanic", "هي بالفعل لعبة حلوة.", VerdictKind.Misconception)]
    [InlineData("ar_EG", "teaching-level", "دي بالفعل مشكلة.", VerdictKind.Misconception)]

    // Arabizi.
    [InlineData("ar_EG", "core-mechanic", "el fe3l howa elly el la3eb by3mlo, el hadaf howa el wosool, w el 2wa3ed bt7ded, w kollohom ma3 ba3d by3mlo ta7addi", VerdictKind.Correct)]
    [InlineData("ar_EG", "teaching-level", "el nour w el 3alamat bywaga el la3eb men gher kalam", VerdictKind.Correct)]

    // Spanish, Russian and Chinese.
    [InlineData("es", "game-loop", "Primero mira qué están tocando los que juegan, o sea, lee las palancas; luego calcula cuánto se mueve cada caballo y al final lo enseña en el cristal. Y otra vez, sin parar, porque si se detuviera un momento dejaría de hacernos caso.", VerdictKind.Correct)]
    [InlineData("es", "game-loop", "El encargado le da a la manivela, los caballos de hojalata se adelantan y la lámpara los proyecta en el cristal.", VerdictKind.Partial)]
    [InlineData("es", "game-loop", "La máquina funciona como una película: los caballos ya tienen la carrera hecha y solo se mira la palanca al principio.", VerdictKind.Misconception)]
    [InlineData("es", "feedback", "Orden: B, D, A, C. Si no suena nada ni se enciende ninguna luz justo al golpear, uno no se entera de si ha valido el golpe, le da otra vez más fuerte, duda y se va.", VerdictKind.Correct)]
    [InlineData("es", "feedback", "La campanilla estaba suelta del martillo y los cables de las lamparillas iban al revés.", VerdictKind.Partial)]
    [InlineData("es", "feedback", "Las campanillas son un adorno; la mesa contaba bien los puntos y lo importante es la puntuación final.", VerdictKind.Misconception)]
    [InlineData("es", "core-mechanic", "Lo que haces todo el rato es girar la carta (la mecánica), la meta es Asuán y las normas impiden saltarse el agua. Sin meta los niños no sabían para qué jugaban, y sin normas ganar era facilísimo. Hacen falta las tres para que haya un desafío.", VerdictKind.Correct)]
    [InlineData("es", "core-mechanic", "Los sobrinos empujaron los barquitos un rato y se fueron, y después los levantaron para acabar en el puerto.", VerdictKind.Partial)]
    [InlineData("es", "core-mechanic", "La mecánica central es la historia de las falucas en el Nilo, y las reglas solo hacen el juego menos divertido.", VerdictKind.Misconception)]
    [InlineData("es", "teaching-level", "Asegura que hay que explicarles el camino, pero los invitados llegaron solos siguiendo los faroles. La claridad y un hito bien visible, como el león, te llevan la vista hacia donde toca, sin que nadie tenga que explicarte nada.", VerdictKind.Correct)]
    [InlineData("es", "teaching-level", "El jardinero colgó faroles hasta la fuente y puso un león de mármol en el primer recodo.", VerdictKind.Partial)]
    [InlineData("es", "teaching-level", "Los faroles son pura decoración; para no perderse en el laberinto hacen falta más letreros.", VerdictKind.Misconception)]
    [InlineData("es", "difficulty-curve", "Con el primero la gente se desanimó porque era imposible de entrada, y con el segundo se aburría. El tercero va de menos a más: cada página pide un pelín más justo cuando el lector ya ha aprendido lo anterior.", VerdictKind.Correct)]
    [InlineData("es", "difficulty-curve", "En el primer cuadernillo puso sus tres acertijos más ingeniosos y casi todos se rindieron en la primera página.", VerdictKind.Partial)]
    [InlineData("es", "difficulty-curve", "Lo más difícil debe ir al principio para enseñar de qué va el juego, aunque algunos se rindan.", VerdictKind.Misconception)]
    [InlineData("es", "playtesting", "Dice que no le hace falta ensayarlo, pero vio con sus propios ojos que las señoras se liaban con los puntos. Tendría que haber corregido esas reglas y habérselo dado a otros jugadores de nuevo, las veces que hiciera falta, antes de mandarlo a la imprenta.", VerdictKind.Correct)]
    [InlineData("es", "playtesting", "El inventor vio la partida en Navidad: dos caballeros discutieron y los niños se inventaron otro juego.", VerdictKind.Partial)]
    [InlineData("es", "playtesting", "El diseñador sabe lo que hace; si los invitados no entendieron las cartas es culpa suya y no hay nada que cambiar.", VerdictKind.Misconception)]
    [InlineData("es", "feedback", "El jugador golpea el tope, suena la campanilla, sonríe y apunta. Cuando no hay respuesta cree que la mesa está rota y se marcha.", VerdictKind.Correct)]
    [InlineData("es", "difficulty-curve", "El primero era muy difícil y la gente lo dejó; el segundo, muy fácil, y se aburrieron; el tercero iba subiendo la dificultad según aprendían los lectores.", VerdictKind.Correct)]
    [InlineData("es", "game-loop", "Percibe qué palancas bajan los jugadores, decide cuánto avanza cada caballo y lo muestra en el cristal; repite eso muchas veces por segundo porque, a diferencia de una película, el resultado depende de lo que hagan.", VerdictKind.Correct)]
    [InlineData("es", "teaching-level", "El laberinto tiene callejones sin salida, y los faroles llevaban a la fuente.", VerdictKind.Partial)]
    [InlineData("es", "teaching-level", "Primero dice que hay que contarles el camino, pero la luz de los faroles los guio hasta la fuente sin letreros.", VerdictKind.Correct)]
    [InlineData("es", "playtesting", "El inventor dice que su juego es perfecto y no necesita ensayos, pero vio que los invitados se perdían. Así el diseñador sabe qué falla: hay que cambiar la regla y volver a probar.", VerdictKind.Correct)]
    [InlineData("ru", "game-loop", "Сначала автомат смотрит, какие рычаги нажаты, потом сдвигает лошадей по правилам, потом зритель видит их новые места на экране. И так по кругу без остановки, иначе всё замрёт и на нажатия никто не отреагирует.", VerdictKind.Correct)]
    [InlineData("ru", "game-loop", "Смотритель вертит рукоятку, лошадки едут, лампа светит на стекло.", VerdictKind.Partial)]
    [InlineData("ru", "game-loop", "Всё идёт только один раз от старта до финиша, как фильм в кинотеатре.", VerdictKind.Misconception)]
    [InlineData("ru", "feedback", "Сначала бросок в отбойник, потом звук и вспышка, потом радость, потом новый прицел. Если стол никак не реагирует, человек не знает, попал ли он, начинает сомневаться и уходит.", VerdictKind.Correct)]
    [InlineData("ru", "feedback", "Звонок соскочил с молоточка, а лампочки подключили наоборот, и гость тряс стол.", VerdictKind.Partial)]
    [InlineData("ru", "feedback", "Лампочки — просто украшение, достаточно показать итоговый счёт.", VerdictKind.Misconception)]
    [InlineData("ru", "core-mechanic", "Действие: открываем карту паруса. Цель: доплыть до Асуана. Правило: лодку нельзя вынимать из воды. Сначала плыть было некуда и дети скучали, это было бесцельно, потом всё стало слишком просто. Только вместе эти три вещи дают интересную игру.", VerdictKind.Correct)]
    [InlineData("ru", "core-mechanic", "Племянники потолкали лодочки и разошлись, а потом перенесли их по воздуху прямо в гавань Асуана.", VerdictKind.Partial)]
    [InlineData("ru", "core-mechanic", "Главная механика — это сюжет про фелюги, а правила только мешают.", VerdictKind.Misconception)]
    [InlineData("ru", "teaching-level", "Садовник пишет, что без объяснений лабиринт не пройти, а сам развесил фонари, и гости дошли. Освещённая тропинка и заметная статуя сами подсказывают, куда идти, без всяких надписей: людям никто ничего не говорил.", VerdictKind.Correct)]
    [InlineData("ru", "teaching-level", "Садовник повесил фонари у фонтана и поставил мраморного льва на повороте.", VerdictKind.Partial)]
    [InlineData("ru", "teaching-level", "Надо поставить больше табличек, а фонари — это украшение сада.", VerdictKind.Misconception)]
    [InlineData("ru", "difficulty-curve", "В первом сразу дали самые заковыристые загадки, и люди сдались. Второй был скучным. В третьем трудность повышалась понемногу, вместе с навыками читателя.", VerdictKind.Correct)]
    [InlineData("ru", "difficulty-curve", "Письма приходили мешками, большинство читателей сдалось на первой странице, потом журнал перестали покупать, потому что слишком просто.", VerdictKind.Partial)]
    [InlineData("ru", "difficulty-curve", "Чем сложнее, тем лучше: надо начинать с самых трудных загадок, а слабые пусть бросают.", VerdictKind.Misconception)]
    [InlineData("ru", "playtesting", "Он хвастается, что игра идеальна, хотя сам видел, как гости запутались. Надо было упростить подсчёт очков, переписать спорное правило и дать поиграть ещё раз другим людям, и так до тех пор, пока не станет понятно.", VerdictKind.Correct)]
    [InlineData("ru", "playtesting", "Он смотрел, как гости паши играли на Рождество: дамы отложили карты, а господа спорили целый час.", VerdictKind.Partial)]
    [InlineData("ru", "playtesting", "Гости сами виноваты, автор лучше знает свою игру, проверять незачем.", VerdictKind.Misconception)]
    [InlineData("ru", "game-loop", "Машина постоянно узнаёт, что нажали игроки, пересчитывает положение лошадей и выводит его на стекло. Если сделать это один раз, она перестанет реагировать.", VerdictKind.Correct)]
    [InlineData("ru", "game-loop", "Чтение ввода, обновление мира, отрисовка — и всё сначала, много раз в секунду, в отличие от фильма.", VerdictKind.Correct)]
    [InlineData("ru", "game-loop", "Лошади бегут, потому что крутят ручку.", VerdictKind.Partial)]
    [InlineData("ru", "feedback", "2, 4, 1, 3. Без звонка и лампочки непонятно, засчитался ли удар, вот люди и бьют снова.", VerdictKind.Correct)]
    [InlineData("ru", "feedback", "Б, Г, А, В. Когда нет обратной связи, игрок думает, что стол сломан, и уходит.", VerdictKind.Correct)]
    [InlineData("ru", "feedback", "Б, Г, А, В", VerdictKind.Misconception)]
    [InlineData("ru", "core-mechanic", "Действие — карта паруса, цель — гавань, правило — не поднимать лодку, нельзя. Без цели незачем ходить, без правил слишком просто.", VerdictKind.Correct)]
    [InlineData("ru", "core-mechanic", "1-Б, 2-В, 3-А", VerdictKind.Misconception)]
    [InlineData("ru", "teaching-level", "Он говорит, что без подсказок лабиринт не выучить, но гости шли на свет фонарей и нашли дорогу сами, никого не спрашивая и без табличек.", VerdictKind.Correct)]
    [InlineData("ru", "difficulty-curve", "В первом сначала самые трудные загадки, люди сдались. Второй всё время одинаково лёгкий, стало скучно. В третьем сложность росла вместе с умением читателя.", VerdictKind.Correct)]
    [InlineData("ru", "difficulty-curve", "Сложность должна оставаться одинаковой, чтобы было честно.", VerdictKind.Misconception)]
    [InlineData("ru", "difficulty-curve", "Лучше сначала самые трудные загадки, у читателей не хватило сил.", VerdictKind.Misconception)]
    [InlineData("ru", "playtesting", "Говорит, что проверять не нужно, но на вечере гости запутались. Надо было исправить правила и снова посмотреть, как играют.", VerdictKind.Correct)]
    [InlineData("zh_CN", "game-loop", "机器先看玩家按了什么，也就是接收输入，然后算出每匹马该往前多少，再把结果画面给大家看。这一套每秒要来好多遍，一停下来，游戏就不理人了。所以得一直转。", VerdictKind.Correct)]
    [InlineData("zh_CN", "game-loop", "铜指头摸操纵杆，铁皮马靠齿轮往前走，把手不停地摇，最后快门打开，灯照在玻璃上。", VerdictKind.Partial)]
    [InlineData("zh_CN", "game-loop", "游戏像电影，开场的时候读一下就行，一次就够了。", VerdictKind.Misconception)]
    [InlineData("zh_CN", "feedback", "先打球，再响铃亮灯，然后玩家高兴，最后瞄准高分的地方。要是打中了却没有任何反应，人家搞不清刚才那下有没有打中，就会一遍遍地试，最后不玩了。", VerdictKind.Correct)]
    [InlineData("zh_CN", "feedback", "铃跟小锤脱开了，小灯的线也接反了，客人打中弹柱，摇了摇台子就走了。", VerdictKind.Misconception)]
    [InlineData("zh_CN", "feedback", "反馈只是装饰，等游戏做完了最后再加也不迟。", VerdictKind.Misconception)]
    [InlineData("zh_CN", "core-mechanic", "动作是翻帆牌走船，目标是进港，规则是船不能离开水。第一版没目标，推来推去没意思；第二版没规矩，一下就到了，太容易。三样缺一不可。", VerdictKind.Correct)]
    [InlineData("zh_CN", "core-mechanic", "侄儿们推着小木船玩了一会儿就走开了，后来把船拎起来，一下就到了阿斯旺的港口。", VerdictKind.Partial)]
    [InlineData("zh_CN", "core-mechanic", "核心机制就是故事，规则只会让人扫兴。", VerdictKind.Misconception)]
    [InlineData("zh_CN", "teaching-level", "他嘴上说不告诉路就没人学得会，可客人们跟着灯笼和狮子就找到了喷泉。可见亮的地方会吸引人走过去，做关卡时用光和显眼的东西带路就行，不用写一大堆文字。", VerdictKind.Correct)]
    [InlineData("zh_CN", "teaching-level", "他沿着小路挂了灯笼，死胡同黑着，还在拐弯处摆了一头石狮子。", VerdictKind.Partial)]
    [InlineData("zh_CN", "teaching-level", "客人老走丢，园丁应该多立几块牌子，玩家只能靠文字学会。", VerdictKind.Misconception)]
    [InlineData("zh_CN", "difficulty-curve", "第一册上来就太难，把人吓跑了；第二册从头简单到尾，读者觉得没劲。第三册由浅入深，读者学会一招才来下一招，所以越读越想读。", VerdictKind.Correct)]
    [InlineData("zh_CN", "difficulty-curve", "第一册开头是三道最巧妙的谜语，第二册太简单，大家不买了，第三册连教授也要犯愁。", VerdictKind.Partial)]
    [InlineData("zh_CN", "difficulty-curve", "难度应该始终一样，这样对谁都公平，而且游戏越难越好。", VerdictKind.Misconception)]
    [InlineData("zh_CN", "playtesting", "他说不用试，可圣诞节那次大家明明看不懂计分。他应该把这当成设计的问题，把计分改简单，也就是调整规则，然后找另一批人再玩一次，看看还卡不卡，没问题了再印。", VerdictKind.Correct)]
    [InlineData("zh_CN", "playtesting", "圣诞节那天他看客人玩过一回，女士们把牌放下了，两位先生争了一个钟头，孩子们拿筹码自己编游戏。", VerdictKind.Partial)]
    [InlineData("zh_CN", "playtesting", "作者最懂自己的游戏，没必要测试，玩不明白是客人的错。", VerdictKind.Misconception)]
    [InlineData("zh_CN", "game-loop", "先感应玩家按了哪根杆，再按规则处理，最后把新画面显示出来。每秒重复很多次，不能像电影那样从头放到尾，因为玩家随时会动。", VerdictKind.Correct)]
    [InlineData("zh_CN", "feedback", "顺序是打球、铃响灯闪、笑、再瞄准。没有响声，客人以为台子坏了，就走了。", VerdictKind.Correct)]
    [InlineData("zh_CN", "core-mechanic", "核心动作是翻帆牌，目标是到港口，规则是船不能离开水面。", VerdictKind.Partial)]
    [InlineData("zh_CN", "teaching-level", "他说没人告诉就学不会，可灯笼一挂，客人都朝着亮处走，没有人告诉他们。", VerdictKind.Correct)]
    [InlineData("zh_CN", "difficulty-curve", "第一册太难，第二册太无聊。难度应该始终跟着玩家的水平走，一点点提高。", VerdictKind.Correct)]
    [InlineData("zh_CN", "difficulty-curve", "应该把最难的放在最后，前面从简单的开始慢慢加，等读者水平上来再加，不然会放弃。", VerdictKind.Correct)]
    [InlineData("zh_CN", "difficulty-curve", "应该把最难的放在最前面，让读者见识一下。", VerdictKind.Misconception)]
    [InlineData("zh_CN", "playtesting", "他却都怪客人。他应该观察他们哪里看不懂，把计分改了，再测试一次。", VerdictKind.Correct)]
    public async Task Judge_gives_authored_verdicts_in_every_locale(string locale, string ideaId, string answer, VerdictKind expected)
    {
        var tutorial = Load(locale);
        var slot = tutorial.Case.Slots.Single(s => s.IdeaId == ideaId);
        var idea = tutorial.Case.Ideas.Single(i => i.Id == ideaId);

        var verdict = await tutorial.Judge.JudgeAsync(idea, slot.Original, answer, PuzzleVersion.Original, 0, locale, CancellationToken.None);

        Assert.Equal(expected, verdict.Kind);
        Assert.False(string.IsNullOrWhiteSpace(verdict.Feedback));
    }

    // Simple Machines, every slot in every language: an answer in the player's own words is correct, a retold prop is
    // partial, and each listed misconception is partial or a misconception (a and b are the accepted kinds).
    [Theory]
    [InlineData("en_GB", "lever", "The block is the pivot; pushing far from it takes less force, but his end has to travel further than the corner rises.", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("en_GB", "lever", "Saad hung on the long iron bar over the oak block and the piano corner rose.", VerdictKind.Partial, VerdictKind.Partial)]
    [InlineData("en_GB", "lever", "The bar made Saad stronger, it creates extra force.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("en_GB", "lever", "The lever means less work for Saad.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("en_GB", "lever", "Both ends of the bar move the same distance.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("ar_EG", "lever", "القرمة هي نقطة الارتكاز، ولما تزق بعيد عنها بتحتاج قوة أقل بس طرفك بيمشي مسافة أكبر.", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("ar_EG", "lever", "سعد اتعلّق في القضيب الحديد فوق القرمة والبيانو اتشال.", VerdictKind.Partial, VerdictKind.Partial)]
    [InlineData("ar_EG", "lever", "سعد بقى أقوى، القضيب بيعمل قوة من العدم.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("ar_EG", "lever", "العتلة بتقلل الشغل.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("ar_EG", "lever", "الطرفين بيمشوا نفس المسافة.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("ar_EG", "lever", "el ersa hya nok6et el irtikaz, w el 2owa a2al bas el masafa akbar", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("fr", "lever", "Le billot sert de point d'appui : en poussant loin de lui il faut moins de force, mais le bout parcourt une plus grande distance.", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("fr", "lever", "Saad s'est pendu à la barre de fer sur le billot de chêne et le piano s'est levé.", VerdictKind.Partial, VerdictKind.Partial)]
    [InlineData("fr", "lever", "La barre crée de la force, Saad est devenu plus fort.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("fr", "lever", "Le levier réduit le travail.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("fr", "lever", "Les deux bouts parcourent la même distance.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("en_GB", "pulley", "Bare beam, single fixed wheel, two lengths, four lengths. One fixed wheel only changes the direction, but each extra length of rope shares the load, so he pulls less but hauls more rope.", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("en_GB", "pulley", "The kitchen boy hauls the cage up the lift on the wheels.", VerdictKind.Partial, VerdictKind.Partial)]
    [InlineData("en_GB", "pulley", "The single pulley halves the force, so it is easier.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("en_GB", "pulley", "More wheels means less work for the boy.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("en_GB", "pulley", "With four lengths he pulls less rope.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("ar_EG", "pulley", "العجلة الثابتة بتغير اتجاه الشد بس، وكل حبل زيادة بيقسم الوزن فبيشد أخف بس بيسحب حبل أكتر.", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("ar_EG", "pulley", "صبي المطبخ بيشد القفص في المصعد على العجل.", VerdictKind.Partial, VerdictKind.Partial)]
    [InlineData("ar_EG", "pulley", "البكرة الواحدة بتقسم القوة نصين.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("ar_EG", "pulley", "العجل الزيادة بيقلل الشغل.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("ar_EG", "pulley", "بالأربعة بيسحب حبل أقل.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("ar_EG", "pulley", "el bakara el wa7da bt3'ayar el itigah bas, w kol 7abl zyada bey2asem el wazn bas el 7abl aktar", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("fr", "pulley", "Une roue fixe ne change que la direction ; chaque brin en plus partage le poids, il tire moins fort mais hale plus de corde.", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("fr", "pulley", "Le garçon de cuisine hisse la cabine du monte-charge sur les roues.", VerdictKind.Partial, VerdictKind.Partial)]
    [InlineData("fr", "pulley", "Une seule poulie divise la force par deux.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("fr", "pulley", "Plus de poulies, c'est moins de travail.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("fr", "pulley", "Avec quatre brins il tire moins de corde.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("en_GB", "ramp", "The gentle long plank needs a smaller push but over a longer distance, and force times distance stays the same.", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("en_GB", "ramp", "They rolled the safe on rollers up the plank on to the lorry.", VerdictKind.Partial, VerdictKind.Partial)]
    [InlineData("en_GB", "ramp", "The steeper ramp is easier because it is shorter.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("en_GB", "ramp", "The long plank means less work for the men.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("ar_EG", "ramp", "اللوح الطويل محتاج زقة أصغر بس على مسافة أطول، والشغل تقريبا هو هو.", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("ar_EG", "ramp", "دحرجوا الخزنة على الدرافيل فوق اللوح للوري.", VerdictKind.Partial, VerdictKind.Partial)]
    [InlineData("ar_EG", "ramp", "المنحدر الأوقف أسهل علشان أقصر.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("ar_EG", "ramp", "اللوح الطويل بيوفر شغل على الرجالة.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("ar_EG", "ramp", "el lo7 el 6awil 3ayez 2owa a2al bas masafa atwal w nafs el shoghl", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("fr", "ramp", "La longue planche douce demande une plus petite poussée mais sur une plus longue distance, et le travail reste le même.", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("fr", "ramp", "Ils ont roulé le coffre sur des rouleaux jusqu'au camion par la planche.", VerdictKind.Partial, VerdictKind.Partial)]
    [InlineData("fr", "ramp", "La rampe plus raide est plus facile, elle est plus courte.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("fr", "ramp", "La longue planche fait moins de travail aux hommes.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("en_GB", "work-in-work-out", "Ten kilos over four metres is 40, but only 36 comes out: the hoist trades a small force over a long distance for a large one, and a little is lost to friction.", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("en_GB", "work-in-work-out", "The boy pulled the rope four metres and the sack of thirty-six kilos rose one metre.", VerdictKind.Partial, VerdictKind.Partial)]
    [InlineData("en_GB", "work-in-work-out", "His hoist really creates work, the sack is heavier than the pull.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("en_GB", "work-in-work-out", "It multiplies the force, so it multiplies the work too.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("en_GB", "work-in-work-out", "A good hoist gives out more work than it takes in.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("ar_EG", "work-in-work-out", "عشرة كيلو في أربعة متر يبقى أربعين، والخارج ستة وتلاتين بس: الونش بيبدّل قوة صغيرة بمسافة طويلة، والفرق بيضيع في الاحتكاك.", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("ar_EG", "work-in-work-out", "الصبي شد الحبل أربعة متر والشوال طلع متر.", VerdictKind.Partial, VerdictKind.Partial)]
    [InlineData("ar_EG", "work-in-work-out", "الونش بيعمل شغل من العدم.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("ar_EG", "work-in-work-out", "لما القوة تتضاعف الشغل بيتضاعف.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("ar_EG", "work-in-work-out", "الونش الكويس بيطلّع شغل أكتر من اللي بياخده.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("ar_EG", "work-in-work-out", "el winsh bey-baddel 2owa so3'ayara b masafa 6awila, w el sho3'l el 5arg a2al shwaya 3ashan el e7tekak", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("fr", "work-in-work-out", "Dix kilos sur quatre mètres font 40, il ne sort que 36 : le palan échange une petite force contre de la distance, et le reste se perd en frottement.", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("fr", "work-in-work-out", "Le garçon a tiré quatre mètres de corde et le sac est monté d'un mètre.", VerdictKind.Partial, VerdictKind.Partial)]
    [InlineData("fr", "work-in-work-out", "Le palan crée du travail.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("fr", "work-in-work-out", "Il multiplie la force, donc le travail est multiplié aussi.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("fr", "work-in-work-out", "Un bon palan rend plus de travail qu'il n'en reçoit.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("en_GB", "screw", "The thread is an inclined plane wrapped round the screw; the hand goes a long way round for a tiny advance, so a small force becomes a large force.", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("en_GB", "screw", "The apprentice leans on the bar of the press and the plate squeezes the books.", VerdictKind.Partial, VerdictKind.Partial)]
    [InlineData("en_GB", "screw", "A screw has nothing to do with a ramp; it is a different kind of machine.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("en_GB", "screw", "The long bar adds strength out of nothing.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("en_GB", "screw", "A finer thread would need a harder push.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("ar_EG", "screw", "السن منحدر ملفوف حوالين البريمة، والإيد بتمشي طريق طويل علشان تقدّم حبة، فقوة صغيرة بتبقى قوة كبيرة.", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("ar_EG", "screw", "الصبي بيتسند على دراع المكبس واللوح بيكبس الكتب.", VerdictKind.Partial, VerdictKind.Partial)]
    [InlineData("ar_EG", "screw", "البريمة ملهاش علاقة بالمنحدر.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("ar_EG", "screw", "الدراع الطويل بيزود قوة من العدم.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("ar_EG", "screw", "السن الأنعم محتاج زقة أجمد.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("ar_EG", "screw", "el sen man7adar malfouf, w el eid btemshi masafa 6awila, fa 2owa so3'ayara bt2a 2owa kbira", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("fr", "screw", "Le filet est une rampe enroulée autour de la vis ; la main fait un long chemin pour une petite avance, donc une petite force devient une grande force.", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("fr", "screw", "L'apprenti s'appuie sur la barre de la presse et le plateau serre les livres.", VerdictKind.Partial, VerdictKind.Partial)]
    [InlineData("fr", "screw", "Une vis n'a rien à voir avec une rampe.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("fr", "screw", "La longue barre ajoute de la force de nulle part.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("fr", "screw", "Un filet plus fin demanderait une poussée plus forte.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("en_GB", "friction", "He says friction can't be reduced, yet oiling the axles made it easier: friction wastes effort as heat, and lubricating reduces that loss.", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("en_GB", "friction", "The servant oiled the trolley's axles and now one porter pushes it with one hand.", VerdictKind.Partial, VerdictKind.Partial)]
    [InlineData("en_GB", "friction", "The oil adds strength to the trolley.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("en_GB", "friction", "With enough oil there is no friction at all.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("en_GB", "friction", "Nothing can reduce friction, the pouring is just a rite.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("ar_EG", "friction", "هو بيقول إن الاحتكاك ما بيقلش، بس التزييت خلّى العربية أسهل: الاحتكاك بيضيّع المجهود والزيت بيقلل الخسارة.", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("ar_EG", "friction", "الخدام زيّت محاور العربية وبقى شيّال واحد يزقها.", VerdictKind.Partial, VerdictKind.Partial)]
    [InlineData("ar_EG", "friction", "الشحم بيزود قوة الآلة.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("ar_EG", "friction", "بالزيت مفيش احتكاك خالص.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("ar_EG", "friction", "مفيش حاجة تقلل الاحتكاك.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("ar_EG", "friction", "el e7tekak bey-day3 el maghood, w el zet bey2alel el 5osara", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("fr", "friction", "Il dit qu'on ne peut pas réduire le frottement, mais l'huile a rendu le chariot plus facile : le frottement gaspille l'effort, et lubrifier réduit cette perte.", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("fr", "friction", "Le domestique a huilé les essieux du chariot et un porteur le pousse d'une main.", VerdictKind.Partial, VerdictKind.Partial)]
    [InlineData("fr", "friction", "L'huile ajoute de la force au chariot.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("fr", "friction", "Avec assez d'huile il n'y a aucun frottement.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("fr", "friction", "Rien ne peut réduire le frottement.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("es", "lever", "El taco hacía de apoyo y la barra giraba sobre él. Como Saad estaba muy lejos y el piano pegado al taco, le bastaba con poca fuerza, pero a cambio su lado tuvo que bajar mucho más de lo que subió la esquina.", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("es", "lever", "Pusieron un taco de roble en el suelo y una barra de hierro encima, y Saad se colgó de la punta.", VerdictKind.Partial, VerdictKind.Partial)]
    [InlineData("es", "lever", "La barra crea fuerza de la nada, por eso Saad pudo con el piano.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("es", "pulley", "B, D, A, C. Con una rueda arriba solo cambias hacia dónde tiras y sigues cargando con todo el peso. Con cuatro tramos cada uno aguanta un trozo y te toca un cuarto, pero tienes que ir recogiendo un montón de metros de cuerda, por eso no se acaba nunca.", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("es", "pulley", "El pinche dice que el montacargas nuevo no se acaba nunca, y Sabbagh ha puesto ruedas arriba y en la cabina.", VerdictKind.Partial, VerdictKind.Partial)]
    [InlineData("es", "pulley", "Una sola polea reduce el peso a la mitad, y con más ruedas en la cabina hay que tirar de menos cuerda.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("es", "ramp", "A con E, B con F, C con D. Escogieron el largo porque así empujas con menos fuerza, aunque andas más metros. Si multiplicas los kilos por los metros siempre salen 400, o sea que el trabajo es el mismo.", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("es", "ramp", "Pusieron la caja fuerte sobre rodillos y la subieron al camión por un tablón de cuatro metros.", VerdictKind.Partial, VerdictKind.Partial)]
    [InlineData("es", "ramp", "La rampa más empinada es más fácil porque acabas antes con la caja fuerte.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("es", "work-in-work-out", "Diez por cuatro son cuarenta y treinta y seis por uno son treinta y seis: sale algo menos de lo que entra, y la diferencia se la come el roce. El aparato solo te deja usar poca fuerza a cambio de tirar durante más camino.", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("es", "work-in-work-out", "El muchacho tiró de cuatro metros de cuerda en el patio y el saco subió un metro delante del sobrino.", VerdictKind.Partial, VerdictKind.Partial)]
    [InlineData("es", "work-in-work-out", "El aparejo multiplica el trabajo del muchacho: la máquina crea energía.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("es", "screw", "La rosca viene a ser una cuesta en espiral. La mano da un montón de vueltas para que la plancha baje casi nada, y por eso empujando con poca fuerza aprietas muchísimo.", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("es", "screw", "El aprendiz se apoya en la barra de la prensa y la plancha baja el ancho de un dedo sobre los libros.", VerdictKind.Partial, VerdictKind.Partial)]
    [InlineData("es", "screw", "El tornillo de la prensa no tiene nada que ver con una rampa; la barra larga añade fuerza.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("es", "friction", "Jura que contra la fricción no hay remedio, pero en su almacén bastó un poco de aceite para que un hombre moviera lo que antes no podían dos. Los ejes secos se comían el esfuerzo; lubricados, la carretilla va con mucha más facilidad.", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("es", "friction", "El criado puso aceite en los ejes de la carretilla y ahora la empuja un mozo con una mano.", VerdictKind.Partial, VerdictKind.Partial)]
    [InlineData("es", "friction", "La grasa añade fuerza a la carretilla, y con bastante aceite el rozamiento desaparece.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("es", "screw", "La rosca es una rampa enrollada. La mano recorre un camino muy largo y la plancha baja poco, así que la fuerza se multiplica.", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("es", "work-in-work-out", "Ninguna máquina da más de lo que recibe: entran 40 y salen 36, el resto se pierde por la fricción. Solo cambia fuerza por distancia.", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("es", "work-in-work-out", "El inventor dice que el aparejo le regala trabajo. Pero 10 por 4 son 40 y 36 por 1 son 36. Se tira con poca fuerza a cambio de más cuerda.", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("es", "lever", "Nada sale de la nada: el taco es el punto de apoyo, y Saad empuja con poca fuerza pero su extremo recorre más.", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("es", "ramp", "El chico cree que la rampa más empinada es más fácil, pero es al revés: la larga pide menos fuerza durante más metros y el trabajo es el mismo.", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("es", "ramp", "La más corta es más fácil porque se camina menos.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("ru", "lever", "Чурбак сработал как точка опоры. Саад давил на длинное плечо, поэтому ему хватило небольшого усилия, зато его конец опустился намного больше, чем поднялось пианино. Выиграл в силе — проиграл в расстоянии.", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("ru", "lever", "Они подложили дубовый чурбак и железный лом под пианино, и Саад повис на конце.", VerdictKind.Partial, VerdictKind.Partial)]
    [InlineData("ru", "lever", "Лом добавляет силы, Саад с ним стал сильнее всех.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("ru", "pulley", "Балка, одно колесо, две ветви, четыре ветви. Колесо наверху просто даёт тянуть вниз, груз от этого не легче. А когда клеть висит на четырёх верёвках, вес распределяется между ними, тянуть вчетверо легче, но и верёвки надо вытащить в четыре раза больше.", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("ru", "pulley", "Поварёнок поднимает клеть, верёвка перекинута через балку или через колёса.", VerdictKind.Partial, VerdictKind.Partial)]
    [InlineData("ru", "pulley", "Одно колесо уменьшает вес вдвое, и с четырьмя колёсами нужно меньше верёвки.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("ru", "ramp", "Отвесно — 400 кг на метр, по двухметровой доске — 200, по четырёхметровой — 100. По длинной доске толкать легче, зато идти дольше. Если умножить силу на путь, работа всякий раз одинаковая.", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("ru", "ramp", "Сейф поставили на катки и закатили по доске на грузовик, люди ворчали.", VerdictKind.Partial, VerdictKind.Partial)]
    [InlineData("ru", "ramp", "По короткой доске легче, потому что меньше работы.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("ru", "work-in-work-out", "Мальчик затратил 10 на 4, то есть 40, а мешок получил 36 на 1, то есть 36. Выходит, работы на выходе чуть меньше, остаток съело трение. Подъёмник просто даёт выигрыш в силе ценой пути.", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("ru", "work-in-work-out", "Мальчик вытянул четыре метра верёвки во дворе, и мешок поднялся на метр при племяннике.", VerdictKind.Partial, VerdictKind.Partial)]
    [InlineData("ru", "work-in-work-out", "Этот подъёмник создаёт энергию и отдаёт больше работы, чем в него вложили.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("ru", "screw", "Если размотать резьбу, получится горка, намотанная на стержень. Рука делает много оборотов по большому кругу, а плита опускается чуть-чуть, зато небольшим усилием книги сжимает очень крепко.", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("ru", "screw", "Подмастерье налегает на рукоять пресса, плита опускается на книги.", VerdictKind.Partial, VerdictKind.Partial)]
    [InlineData("ru", "screw", "В прессе спрятана пружина, она добавляет силы из ниоткуда.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("ru", "friction", "Пишет, что трение не победить, а у самого тележка после смазки поехала от одной руки. Пока оси были сухие, силы уходили на трение, а масло эти потери снизило.", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("ru", "friction", "Перед салазками стоит человек с кувшином, а статую тянут вереницы людей.", VerdictKind.Partial, VerdictKind.Partial)]
    [InlineData("ru", "friction", "Смазка прибавляет машине силы, и трение исчезает.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("ru", "lever", "Чурбак — опора. Чем длиннее плечо, тем меньше силы нужно, но конец лома проходит больший путь.", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("ru", "lever", "Лом опирался на чурбак, Саад не стал сильнее: с длинным концом нужно меньше усилий, зато путь длиннее.", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("ru", "lever", "Лом уменьшает работу.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("ru", "pulley", "Одно колесо только меняет направление. С четырьмя ветвями вес делится на четыре части, но верёвки нужно вытянуть в четыре раза больше.", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("ru", "pulley", "В, другое потом. Одно колесо силу не меняет, четыре верёвки делят груз, поэтому тянуть надо дольше.", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("ru", "pulley", "Первый способ, второй, третий, четвёртый. Верёвки много, направление вниз.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("ru", "ramp", "Чем длиннее доска, тем меньше усилие, но тем длиннее путь. Работа одинаковая: 400 в каждом случае.", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("ru", "ramp", "Крутой настил легче, он короче.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("ru", "work-in-work-out", "10×4=40, 36×1=36: на выходе меньше, чем вложено, часть ушла на трение. Он меняет силу на расстояние.", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("ru", "work-in-work-out", "Подъёмник отдаёт больше, чем получает.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("ru", "screw", "Резьба — это наклонная плоскость вокруг стержня. Рука проходит большой круг, плита сдвигается чуть-чуть, поэтому сила большая.", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("ru", "screw", "Железо живое.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("ru", "friction", "Он говорит, что трение не уменьшить, но после смазки осей тележку толкает один. Смазка снижает трение.", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("ru", "friction", "Трение ничем нельзя уменьшить.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("zh_CN", "lever", "垫木当了支点。萨阿德离支点远，所以用不了多大劲，很小的力就把琴角撬起来了；可是他那头得往下走老长一段，比琴角升起的距离长得多。省了力，费了路，没占到便宜。", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("zh_CN", "lever", "垫木放在钢琴旁边，铁棍搁在上面，萨阿德吊在远的那一头，琴角就抬起来了。", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("zh_CN", "lever", "铁棍给了萨阿德额外的力气，他真的变强了，还省了功。", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("zh_CN", "pulley", "顺序是光横梁、一个定滑轮、两段绳、四段绳。只有一个轮子的时候，不过是改成往下拉，分量一点没少；四段绳子一起分担，拉起来轻多了，可是要拉的绳子也长得多，是原来的四倍，所以小厮觉得拉不完。", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("zh_CN", "pulley", "顶上两个轮子，吊厢上两个轮子，小厮把装满东西的吊厢拉高了一层楼，他往下拉绳子。", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("zh_CN", "pulley", "一个滑轮就能减少一半的力，滑轮越多做的功更少。", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("zh_CN", "ramp", "直接抬是400公斤一米，两米板是200公斤两米，四米板是100公斤四米。板子越长，推起来越省力，可是要多走路。推力乘上路程，三次的功都一样，所以谁也没占便宜。", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("zh_CN", "ramp", "保险柜搁在滚杠上，伙计们用最长的木板把它推上了卡车，只抱怨走得久。", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("zh_CN", "ramp", "陡坡更省力，用木板可以省功。", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("zh_CN", "work-in-work-out", "男孩那边十乘四是四十，麻袋那边三十六乘一是三十六，出来的反而少一些。他的机器只是用更长的距离换来更大的力，剩下那四份被摩擦吃掉了。", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("zh_CN", "work-in-work-out", "男孩拉出四米绳子，三十六公斤的麻袋在院子里升高了一米，侄子可以作证。", VerdictKind.Partial, VerdictKind.Partial)]
    [InlineData("zh_CN", "work-in-work-out", "起重器能创造能量，男孩使一点劲就得到了额外的功。", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("zh_CN", "screw", "把螺纹展开，其实就是一条坡，一圈圈卷在铁杆上。学徒的手要绕很多圈，压板才下去一点点，所以他轻轻使劲就能换来很大的压力。力气是拿路程换的。", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("zh_CN", "screw", "学徒一只手按在横杆上，压板往书上落了一指宽，他问铁是不是活的。", VerdictKind.Partial, VerdictKind.Partial)]
    [InlineData("zh_CN", "screw", "螺纹和斜面没有关系，是长杆凭空增加了力气。", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("zh_CN", "friction", "博士说摩擦没法对付，可他的小推车上了油，一个人单手就推走了，这不是打自己嘴巴吗？摩擦会把力气白白变成热，涂了油，浪费就减少，推起来也容易。往滑橇前面倒水大概也是这个道理。", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("zh_CN", "friction", "有个人站在滑橇前面往地上倒水，博士说那是仪式，他的仆人给小推车的轮轴上了油。", VerdictKind.Partial, VerdictKind.Partial)]
    [InlineData("zh_CN", "friction", "给轮轴上油就能完全消除摩擦，还能给机器力量。", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("zh_CN", "work-in-work-out", "投入是10乘4等于40，输出是36乘1等于36，反而少了。起重器只是拿距离来换力气。", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("zh_CN", "ramp", "垂直是400公斤一米，两米板200公斤，四米板100公斤。板越长越省力，但要多走，乘起来都是400。", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("zh_CN", "friction", "他说摩擦没法减少，可是车轴抹点油以后就好推了，摩擦小了。", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("zh_CN", "lever", "垫木是支点，他在远处用力，一点力就够了，但是他那头要往下走一大截。力气没有变大，也不省功。", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("zh_CN", "screw", "螺纹其实就是一条绕起来的坡，手要转很多圈，压板才下去一点，所以压力更大。", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("zh_CN", "pulley", "光横梁、单个轮子、两段绳、四段绳。单个轮子重量没变，四段绳子一起分担，但是绳子要拉四米才升一米。", VerdictKind.Correct, VerdictKind.Correct)]
    [InlineData("es", "friction", "Con bastante aceite la máquina trabaja sin ningún rozamiento.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("es", "friction", "Bien engrasado, el carro rueda sin ninguna fricción.", VerdictKind.Partial, VerdictKind.Misconception)]
    [InlineData("zh_CN", "friction", "没有什么能减少摩擦。", VerdictKind.Misconception, VerdictKind.Misconception)]
    public async Task Simple_machines_judge_teaches_the_trade_of_force_for_distance(string locale, string ideaId, string answer, VerdictKind a, VerdictKind b)
    {
        var machines = TutorialContent.LoadCase(TutorialContent.SimpleMachinesId, locale);
        var slot = machines.Case.Slots.Single(s => s.IdeaId == ideaId);
        var idea = machines.Case.Ideas.Single(i => i.Id == ideaId);

        var verdict = await machines.Judge.JudgeAsync(idea, slot.Original, answer, PuzzleVersion.Original, 0, locale, CancellationToken.None);

        Assert.Contains(verdict.Kind, new[] { a, b });
        Assert.False(string.IsNullOrWhiteSpace(verdict.Feedback));
    }

    [Theory]
    [MemberData(nameof(CasesAndLocales))]
    public void Every_reference_answer_is_judged_correct(string caseId, string locale)
    {
        var tutorial = TutorialContent.LoadCase(caseId, locale);
        foreach (var slot in tutorial.Case.Slots)
        {
            var judge = tutorial.JudgeContent.Slots.Single(s => s.IdeaId == slot.IdeaId);
            Assert.Equal(VerdictKind.Correct, StaticLearningJudge.Classify(judge, slot.Original, slot.Original.ReferenceAnswer, locale));
            Assert.Equal(VerdictKind.Correct, StaticLearningJudge.Classify(judge, slot.Remedial, slot.Remedial.ReferenceAnswer, locale));
        }
    }

    [Theory]
    [MemberData(nameof(CasesAndLocales))]
    public void Bare_items_prop_text_or_question_never_pass(string caseId, string locale)
    {
        var tutorial = TutorialContent.LoadCase(caseId, locale);
        foreach (var slot in tutorial.Case.Slots)
        {
            var judge = tutorial.JudgeContent.Slots.Single(s => s.IdeaId == slot.IdeaId);
            foreach (var puzzle in new[] { slot.Original, slot.Remedial })
            {
                if (puzzle.Items.Count > 0)
                {
                    Assert.NotEqual(VerdictKind.Correct, StaticLearningJudge.Classify(judge, puzzle, string.Join(" ", puzzle.Items), locale));
                }

                Assert.NotEqual(VerdictKind.Correct, StaticLearningJudge.Classify(judge, puzzle, puzzle.PropText, locale));
                Assert.Equal(VerdictKind.Misconception, StaticLearningJudge.Classify(judge, puzzle, puzzle.Question, locale));
                Assert.Equal(VerdictKind.Misconception, StaticLearningJudge.Classify(judge, puzzle, "I have no idea.", locale));
            }
        }
    }

    // Spanish stems lie inside English and French words, and the other way round, so the two never judge one answer.
    [Theory]
    [InlineData("en_GB", "fr", "game-development", "feedback", "Le joueur a entendu la sonnette.", VerdictKind.Partial)]
    [InlineData("en_GB", "en_GB", "game-development", "game-loop", "They've pressed the levers, the rules decide, and again every turn.", VerdictKind.Partial)]
    [InlineData("en_GB", "en_GB", "game-development", "feedback", "The bell and the lamps make it a contest of frustration.", VerdictKind.Partial)]
    [InlineData("en_GB", "en_GB", "game-development", "difficulty-curve", "It was gradual and practically nobody was bored.", VerdictKind.Partial)]
    [InlineData("en_GB", "en_GB", "simple-machines", "lever", "The problem is that I do not know.", VerdictKind.Misconception)]
    [InlineData("fr", "fr", "simple-machines", "lever", "Le problème est difficile.", VerdictKind.Misconception)]
    [InlineData("es", "es", "simple-machines", "lever", "El problema es difícil.", VerdictKind.Misconception)]
    [InlineData("es", "es", "game-development", "feedback", "El diseñador sabe lo que hace; si los invitados no entendieron las cartas es culpa suya y no hay nada que cambiar.", VerdictKind.Partial)]
    [InlineData("es", "es", "simple-machines", "screw", "La carta del barco dice que nadie se va.", VerdictKind.Misconception)]
    [InlineData("es", "en_GB", "simple-machines", "lever", "The problem is that I do not know.", VerdictKind.Misconception)]
    [InlineData("es", "es", "simple-machines", "friction", "El aceite reduce el rozamiento, así que cada fuerza cunde más.", VerdictKind.Correct)]
    [InlineData("zh_CN", "zh_CN", "simple-machines", "friction", "上油减少摩擦，完全没有摩擦是不可能的。", VerdictKind.Correct)]
    public void Terms_of_one_language_do_not_judge_another(
        string gameLocale, string answerLocale, string caseId, string ideaId, string answer, VerdictKind expected)
    {
        var tutorial = TutorialContent.LoadCase(caseId, answerLocale);
        var judge = tutorial.JudgeContent.Slots.Single(s => s.IdeaId == ideaId);
        var puzzle = tutorial.Case.Slots.Single(s => s.IdeaId == ideaId).Original;

        Assert.Equal(expected, StaticLearningJudge.Classify(judge, puzzle, answer, gameLocale));
    }

    [Theory]
    [MemberData(nameof(CasesAndLocales))]
    public void Reference_answers_count_whatever_the_game_language_except_Spanish_outside_a_Spanish_game(string caseId, string answerLocale)
    {
        var tutorial = TutorialContent.LoadCase(caseId, answerLocale);
        foreach (var gameLocale in Locales.All.Select(l => l.Code).Where(l => answerLocale != "es" || l == "es"))
        {
            foreach (var slot in tutorial.Case.Slots)
            {
                var judge = tutorial.JudgeContent.Slots.Single(s => s.IdeaId == slot.IdeaId);
                Assert.Equal(VerdictKind.Correct, StaticLearningJudge.Classify(judge, slot.Original, slot.Original.ReferenceAnswer, gameLocale));
            }
        }
    }

    [Theory]
    [InlineData("ru", "simple-machines", "lever", "Лом на опоре, меньше силы, больше расстояние. Энергия из ничего не берётся.", VerdictKind.Correct)]
    [InlineData("ru", "simple-machines", "lever", "Лом на опоре, меньше силы, больше расстояние. Энергия из ничего не создаётся.", VerdictKind.Correct)]
    [InlineData("ru", "simple-machines", "lever", "Лом на опоре, меньше силы, больше расстояние. Сила из ничего не возникает.", VerdictKind.Correct)]
    [InlineData("ru", "simple-machines", "lever", "Лом на опоре, меньше силы, больше расстояние. Лишняя сила ниоткуда не берётся.", VerdictKind.Correct)]
    [InlineData("ru", "simple-machines", "lever", "Лом на опоре, меньше силы, больше расстояние, но выигрыш в работе отсутствует.", VerdictKind.Correct)]
    [InlineData("ru", "simple-machines", "friction", "Масло уменьшает трение, силы теряются меньше, но трение исчезнуть совсем не может.", VerdictKind.Correct)]
    [InlineData("ru", "simple-machines", "friction", "Масло уменьшает трение, но трение исчезает и мешать не может.", VerdictKind.Partial)]
    [InlineData("ru", "simple-machines", "lever", "Лом на опоре, меньше силы, больше расстояние. Лом добавляет силы которых человек не может дать.", VerdictKind.Partial)]
    [InlineData("ru", "simple-machines", "lever", "Лом на опоре, меньше силы, больше расстояние. Лом добавляет силы, человек так не может.", VerdictKind.Partial)]
    [InlineData("es", "simple-machines", "lever", "La palanca gira sobre su apoyo: menos fuerza y más distancia, como dice the lever law.", VerdictKind.Correct)]
    [InlineData("es", "simple-machines", "lever", "Gira sobre su apoyo, menos fuerza, más distancia, igual que dans le livre.", VerdictKind.Correct)]
    [InlineData("es", "simple-machines", "lever", "Gira sobre su apoyo, menos fuerza, más distancia. El trabajo gratis no se consigue.", VerdictKind.Correct)]
    [InlineData("es", "simple-machines", "lever", "The bar turns on its pivot: less force, but a longer distance.", VerdictKind.Correct)]
    [InlineData("es", "simple-machines", "lever", "La barre pivote : moins de force, mais plus de distance.", VerdictKind.Correct)]
    [InlineData("es", "game-development", "playtesting", "Hay que observar jugadores reales, corregir y repetir, of course.", VerdictKind.Correct)]
    [InlineData("zh_CN", "simple-machines", "lever", "铁棍绕支点转，用小的力走更长的距离，并不因为省功。", VerdictKind.Correct)]
    [InlineData("zh_CN", "simple-machines", "lever", "铁棍绕支点转，用小的力走更长的距离，没有因为省力而省功。", VerdictKind.Correct)]
    [InlineData("zh_CN", "simple-machines", "lever", "铁棍绕支点转，用小的力走更长的距离，不累因为省功。", VerdictKind.Partial)]
    public void Denials_after_the_claim_and_borrowed_words_keep_the_verdict(
        string locale, string caseId, string ideaId, string answer, VerdictKind expected)
    {
        var tutorial = TutorialContent.LoadCase(caseId, locale);
        var judge = tutorial.JudgeContent.Slots.Single(s => s.IdeaId == ideaId);
        var puzzle = tutorial.Case.Slots.Single(s => s.IdeaId == ideaId).Original;

        Assert.Equal(expected, StaticLearningJudge.Classify(judge, puzzle, answer, locale));
    }

    // Some Russian and Chinese terms are only digits ("10:50"), so it is the answer's script that lets them in.
    [Fact]
    public void Russian_and_Chinese_terms_need_their_own_script_in_the_answer()
    {
        var latin = FoldedAnswer.Of("10:50 36 40 the work قوة", "zh_CN");

        Assert.All(["ru", "zh_CN", "es"], locale => Assert.False(latin.Takes(locale)));
        Assert.True(FoldedAnswer.Of("в 10:50", "en_GB").Takes("ru"));
        Assert.True(FoldedAnswer.Of("10:50的时候", "en_GB").Takes("zh_CN"));
    }

    [Fact]
    public async Task Arabic_spelling_variants_are_folded()
    {
        var tutorial = Load("ar_EG");
        var slot = tutorial.Case.Slots.Single(s => s.IdeaId == "difficulty-curve");
        var idea = tutorial.Case.Ideas.Single(i => i.Id == "difficulty-curve");

        // Taa marbuta written as haa, hamza on alef dropped, and diacritics added: all fold to the authored terms.
        foreach (var answer in new[]
        {
            "التحدي لازم يزيد بالتدريج على قد مهارة اللاعب، وإلا يزهق أو يستسلم.",
            "التحدى لازم يزيد بالتدريج على قد مهاره اللاعب، والا يزهق او يستسلم.",
            "التَّحدّي لازِم يزيد بالتَّدريج على قدّ مهارةِ اللاعب، وإلّا يزهق أو يستسلم.",
        })
        {
            var verdict = await tutorial.Judge.JudgeAsync(idea, slot.Original, answer, PuzzleVersion.Original, 0, "ar_EG", CancellationToken.None);
            Assert.Equal(VerdictKind.Correct, verdict.Kind);
        }
    }

    [Fact]
    public async Task Answers_in_another_language_than_the_case_are_judged_too()
    {
        var tutorial = Load("ar_EG");
        var slot = tutorial.Case.Slots.Single(s => s.IdeaId == "game-loop");
        var idea = tutorial.Case.Ideas.Single(i => i.Id == "game-loop");

        var english = await tutorial.Judge.JudgeAsync(
            idea, slot.Original, "It reads the input, updates the state and shows it, over and over.", PuzzleVersion.Original, 0, "en_GB", CancellationToken.None);
        var arabizi = await tutorial.Judge.JudgeAsync(
            idea, slot.Original, "bt2ra el input w t3mel update w bt3rd el soura w tekrar", PuzzleVersion.Original, 0, "ar_EG", CancellationToken.None);

        Assert.Equal(VerdictKind.Correct, english.Kind);
        Assert.Equal(VerdictKind.Correct, arabizi.Kind);
    }

    [Theory]
    [MemberData(nameof(CasesAndLocales))]
    public async Task Hints_escalate_on_a_slot_and_never_give_the_answer_early(string caseId, string locale)
    {
        var tutorial = TutorialContent.LoadCase(caseId, locale);
        using var session = tutorial.StartSession(new ManualClock());
        session.Locale = locale;
        var hints = new List<string?>();

        var misconception = await session.SubmitAnswerAsync("slot5", "?? ...", CancellationToken.None);
        for (var i = 0; i < 4; i++)
        {
            hints.Add((await session.SubmitAnswerAsync("slot5", "?? ...", CancellationToken.None)).Verdict!.Hint);
        }

        Assert.Equal(VerdictKind.Misconception, misconception.Verdict!.Kind);
        Assert.Null(misconception.Verdict.Hint);
        Assert.Equal(PuzzleVersion.Remedial, session.Progress("slot5").Version);
        var idea = tutorial.Case.Slots.Single(slot => slot.SlotId == "slot5").IdeaId;
        var judge = tutorial.JudgeContent.ForHand(idea) ?? tutorial.JudgeContent.Slots.Single(s => s.IdeaId == idea);
        Assert.Equal(new[] { 0, 1, 2, 2 }.Select(level => judge.Hints[level][locale]), hints);
        Assert.Equal(3, session.Progress("slot5").HintLevel);
        Assert.Distinct(hints.Take(3));
    }

    [Theory]
    [MemberData(nameof(LocalesAndKillers))]
    public async Task Full_offline_playthrough_solves_the_case_without_a_model(string caseId, string locale, string killer)
    {
        var tutorial = TutorialContent.LoadCase(caseId, locale, killer);
        var innocent = killer == "samir" ? "gamal" : "samir";
        var p = TutorialContent.LinePrefix(caseId);
        var model = new ThrowingChatModel();
        using var session = new InvestigationSession(
            tutorial.Case, tutorial.Template, tutorial.Compiled, model, tutorial.Judge, null, new ManualClock());
        var found = new List<EvidenceEntry>();
        session.EvidenceFound += found.Add;

        // Before any evidence, each suspect has only their account of the night, and neither cracks.
        Assert.Equal([$"{p}q.{killer}.night"], session.MenuFor(killer).Select(q => q.Id));
        Assert.Equal($"{p}a.{killer}.night", Ask(session, killer, $"{p}q.{killer}.night"));
        Assert.Equal([$"{p}q.{innocent}.night"], session.MenuFor(innocent).Select(q => q.Id));

        foreach (var slot in tutorial.Case.Slots)
        {
            var result = await session.SubmitAnswerAsync(slot.SlotId, slot.Original.ReferenceAnswer, CancellationToken.None);
            Assert.Equal(VerdictKind.Correct, result.Verdict!.Kind);
            Assert.Null(result.Verdict.Hint);
            session.Update(0.1);
        }

        Assert.Equal(Enumerable.Range(1, 6).Select(i => $"{killer}-{i}"), found.Select(e => e.EvidenceId));
        Assert.All(found, e => Assert.DoesNotContain("PLACEHOLDER", e.Text, StringComparison.Ordinal));
        Assert.True(session.World.GetFlag(CaseCompiler.KillerChainComplete));

        // Evidence opened the interrogation, the complete chain cracks the killer's lies, and the clearing piece
        // gives the innocent suspect his answer. The innocent one never cracks.
        if (killer == "samir")
        {
            var samirMenu = caseId == OfflineCaseIndex.DefaultId
                ? new[] { "night", "case", "hinge", "card", "stair" }
                : ["night", "case", "hinge", "ledger", "stair"];
            Assert.Equal(samirMenu.Select(q => $"{p}q.samir.{q}"), session.MenuFor("samir").Select(q => q.Id));
            Assert.Equal($"{p}a.samir.stair.cracked", Ask(session, "samir", $"{p}q.samir.stair"));
            Assert.Equal($"{p}a.samir.night.cracked", Ask(session, "samir", $"{p}q.samir.night"));
            Assert.Equal($"{p}a.gamal.quarrel.cleared", Ask(session, "gamal", $"{p}q.gamal.quarrel"));
        }
        else
        {
            Assert.Equal(
                new[] { "night", "samir", "tin", "blotter", "tura", "slate" }.Select(q => $"{p}q.gamal.{q}"),
                session.MenuFor("gamal").Select(q => q.Id));
            Assert.Equal($"{p}a.gamal.slate.cracked", Ask(session, "gamal", $"{p}q.gamal.slate"));
            Assert.Equal(new[] { "night", "debt", "cheque" }.Select(q => $"{p}q.samir.{q}"), session.MenuFor("samir").Select(q => q.Id));
            Assert.Equal($"{p}a.samir.cheque", Ask(session, "samir", $"{p}q.samir.cheque"));
            Assert.Equal($"{p}a.samir.night", Ask(session, "samir", $"{p}q.samir.night"));
            Assert.Equal($"{p}a.samir.debt", Ask(session, "samir", $"{p}q.samir.debt"));
        }

        Assert.Contains(session.MenuFor("nawal"), q => q.Id == "gen.q.nawal");

        var judge = tutorial.JudgeContent.AccusationFor(killer)!;
        var explanation = judge.Groups[0].Terms[locale][0] + " " + judge.Groups[1].Terms[locale][0];
        var accusation = await session.AccuseAsync(killer, explanation, CancellationToken.None);

        Assert.Equal(AccusationStatus.Judged, accusation.Status);
        var debrief = accusation.Debrief!;
        Assert.True(debrief.Solved);
        Assert.Equal(killer, debrief.KillerId);
        Assert.Equal(new[] { 2, 3, 5, 6 }.Select(i => $"{killer}-{i}"), debrief.KillerChain.Select(e => e.EvidenceId));
        Assert.Equal(tutorial.Case.Ideas.Select(i => i.Id), debrief.IdeasInFoundOrder.Select(i => i.Id));
        Assert.Empty(debrief.UnsolvedIdeaIds);
        Assert.Equal(judge.Feedback.Solved[locale], debrief.Feedback);
        Assert.Equal(0, model.Calls);
    }

    [Theory]
    [MemberData(nameof(CasesAndKillers))]
    public void Every_line_each_killers_run_needs_is_authored_in_every_locale(string caseId, string killer)
    {
        var tutorial = TutorialContent.LoadCase(caseId, "en_GB", killer);
        var ids = tutorial.Compiled.StaticNpcs
            .SelectMany(n => n.Questions.SelectMany(q => q.Answers.Select(a => a.AnswerId).Prepend(q.Id)))
            .Where(id => id.StartsWith(TutorialContent.LinePrefix(caseId), StringComparison.Ordinal))
            .Concat(tutorial.Template.Evidence[killer].Select(e => e.TextKey));

        Assert.Empty(tutorial.Text.Validate(ids));
        Assert.All(
            tutorial.Template.Evidence[killer],
            e => Assert.All(Locales.All, l => Assert.DoesNotContain("PLACEHOLDER", tutorial.Text.Resolve(e.TextKey, l.Code), StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData("game-development", "gamal", "He took cyanide from the library tin and lied about the speech notes on the footman's slate.")]
    [InlineData("game-development", "samir", "He was in debt, and a thread of his velvet is on the cabinet hinge.")]
    [InlineData("simple-machines", "gamal", "He took cyanide from the library tin and lied about the speech notes on the footman's slate.")]
    [InlineData("simple-machines", "samir", "He pawned his rings at a goldsmith in the Sagha, and the kitchen boy at the service lift saw him come down the servants' stair.")]
    public async Task Each_killer_is_solved_by_reasoning_from_their_own_chain(string caseId, string killer, string explanation)
    {
        var tutorial = TutorialContent.LoadCase(caseId, "en_GB", killer);
        using var session = tutorial.StartSession(new ManualClock());
        await Solve(session, tutorial, "slot1", "slot2", "slot3", "slot4", "slot5", "slot6");

        var accusation = await session.AccuseAsync(killer, explanation, CancellationToken.None);

        Assert.True(accusation.Debrief!.Solved);
    }

    // Tura counts only as a word of its own: Spanish "escritura" and "lectura" end in it.
    [Theory]
    [InlineData("en_GB", "It all goes back to Tura, and the cyanide came from the library tin.", true)]
    [InlineData("fr", "Tout remonte à Tura, et le cyanure vient de la boîte de la bibliothèque.", true)]
    [InlineData("ar_EG", "الحكاية كلها من طرة، والسيانيد من علبة المكتبة.", true)]
    [InlineData("en_GB", "The cyanide came from the library tin, going by the escritura and the lectura.", false)]
    public async Task Tura_is_a_reason_only_as_a_whole_word(string locale, string explanation, bool solved)
    {
        foreach (var caseId in TutorialContent.CaseIds)
        {
            var tutorial = TutorialContent.LoadCase(caseId, locale, "gamal");
            using var session = tutorial.StartSession(new ManualClock());
            await Solve(session, tutorial, "slot1", "slot2", "slot3", "slot4", "slot5", "slot6");

            var accusation = await session.AccuseAsync("gamal", explanation, CancellationToken.None);

            Assert.True(accusation.Debrief!.Solved == solved, caseId);
        }
    }

    // The footman's word in the text, and the one an earlier version of it used.
    [Theory]
    [InlineData("السيانيد من علبة المكتبة، والسفرجي شافه.", true)]
    [InlineData("السيانيد من علبة المكتبة، والفرّاش شافه.", true)]
    [InlineData("السيانيد من علبة المكتبة، وحد شافه.", false)]
    public async Task The_footman_counts_by_either_Arabic_word(string explanation, bool solved)
    {
        foreach (var caseId in TutorialContent.CaseIds)
        {
            var tutorial = TutorialContent.LoadCase(caseId, "ar_EG", "gamal");
            using var session = tutorial.StartSession(new ManualClock());
            await Solve(session, tutorial, "slot1", "slot2", "slot3", "slot4", "slot5", "slot6");

            var accusation = await session.AccuseAsync("gamal", explanation, CancellationToken.None);

            Assert.True(accusation.Debrief!.Solved == solved, caseId);
        }
    }

    [Fact]
    public async Task Reasons_for_the_other_run_do_not_solve_this_one()
    {
        var tutorial = TutorialContent.Load("en_GB", "gamal");
        using var session = tutorial.StartSession(new ManualClock());
        await Solve(session, tutorial, "slot1", "slot2", "slot3", "slot4", "slot5", "slot6");

        var accusation = await session.AccuseAsync("gamal", "The velvet on the hinge and the kitchen boy on the servants' stair.", CancellationToken.None);

        Assert.False(accusation.Debrief!.Solved);
    }

    [Fact]
    public async Task Offline_session_from_the_loader_holds_no_model_and_plays()
    {
        var tutorial = Load("en_GB");
        using var session = tutorial.StartSession(new ManualClock());

        var result = await session.SubmitAnswerAsync("slot1", tutorial.Case.Slots[0].Original.ReferenceAnswer, CancellationToken.None);
        session.Update(60);

        Assert.True(session.IsOffline);
        Assert.Empty(session.Agents);
        Assert.Equal(VerdictKind.Correct, result.Verdict!.Kind);
    }

    [Fact]
    public async Task Wrong_accusation_closes_the_case_wrongly()
    {
        var tutorial = Load("en_GB");
        var model = new ThrowingChatModel();
        using var session = Offline(tutorial);
        await Solve(session, tutorial, "slot1", "slot2", "slot3", "slot4");

        var accusation = await session.AccuseAsync("gamal", "Nadia's notebook says he quarrelled with the Pasha about the office.", CancellationToken.None);

        var debrief = accusation.Debrief!;
        Assert.False(debrief.Solved);
        Assert.Equal("samir", debrief.KillerId);
        Assert.Equal("gamal", debrief.AccusedId);
        Assert.Equal(tutorial.JudgeContent.AccusationFor("samir")!.Feedback.WrongSuspect["en_GB"], debrief.Feedback);
        Assert.Equal(4, debrief.KillerChain.Count);
        Assert.Equal(["game-loop", "feedback", "core-mechanic", "teaching-level"], debrief.IdeasInFoundOrder.Select(i => i.Id));
        Assert.Equal(2, debrief.UnsolvedIdeaIds.Count);
        Assert.Equal(AnswerStatus.Closed, (await session.SubmitAnswerAsync("slot5", "anything", CancellationToken.None)).Status);
        Assert.Equal(0, model.Calls);
    }

    [Fact]
    public async Task Right_killer_with_no_reasoning_is_not_solved()
    {
        var tutorial = Load("en_GB");
        using var session = tutorial.StartSession(new ManualClock());
        await Solve(session, tutorial, "slot1", "slot2", "slot3", "slot4", "slot5", "slot6");

        var accusation = await session.AccuseAsync("samir", "I just have a feeling about him.", CancellationToken.None);

        Assert.False(accusation.Debrief!.Solved);
        Assert.Equal(tutorial.JudgeContent.AccusationFor("samir")!.Feedback.WeakReasoning["en_GB"], accusation.Debrief.Feedback);
    }

    [Theory]
    [MemberData(nameof(AllCases))]
    public void Npc_topic_lines_do_not_give_away_reference_answers(string caseId)
    {
        foreach (var locale in Locales.All)
        {
            var tutorial = TutorialContent.LoadCase(caseId, locale.Code);
            Assert.DoesNotContain(CaseValidator.Validate(tutorial.Case, tutorial.Template), p => p.Code == CaseProblemCode.NpcLineLeaksAnswer);
            Assert.All(tutorial.Case.NpcLines, line => Assert.NotEqual(
                VerdictKind.Correct,
                StaticLearningJudge.Classify(
                    tutorial.JudgeContent.Slots.Single(s => s.IdeaId == line.IdeaId),
                    tutorial.Case.Slots.Single(s => s.IdeaId == line.IdeaId).Original,
                    line.Answer,
                    locale.Code)));
        }
    }

    [Theory]
    [MemberData(nameof(CasesAndKillers))]
    public async Task The_accusation_opens_only_once_the_false_lead_is_cleared_and_two_pieces_point_at_the_killer(string caseId, string killer)
    {
        var tutorial = TutorialContent.LoadCase(caseId, "en_GB", killer);
        using var session = tutorial.StartSession(new ManualClock());
        var states = new List<bool> { session.CanAccuse };

        // slot1 points at the innocent suspect, slot2 and slot3 at the killer, slot4 clears the innocent one.
        foreach (var slot in new[] { "slot1", "slot2", "slot4", "slot3" })
        {
            await Solve(session, tutorial, slot);
            states.Add(session.CanAccuse);
        }

        Assert.Equal([false, false, false, false, true], states);
    }

    [Theory]
    [MemberData(nameof(CasesAndKillers))]
    public async Task A_physical_clue_can_establish_a_fact_but_its_puzzle_cannot_score_it_again(string caseId, string killer)
    {
        var tutorial = TutorialContent.LoadCase(caseId, "en_GB", killer);
        using var session = tutorial.StartSession(new ManualClock());
        var first = killer == "samir" ? "cigarette_case" : "fumigation_register";
        var second = killer == "samir" ? "velvet_thread" : "blotter";
        Assert.True(session.DiscoverSceneEvidence(first));
        await Solve(session, tutorial, "slot2");
        await Solve(session, tutorial, "slot4");
        Assert.False(session.CanAccuse);
        Assert.True(session.DiscoverSceneEvidence(second));
        Assert.True(session.CanAccuse);
        var explanation = killer == "samir" ? "A pawn ticket and green velvet on the hinge." : "The register and the blotter.";
        var result = await session.AccuseAsync(killer, explanation, CancellationToken.None);
        Assert.True(result.Debrief!.Solved);
    }

    [Fact]
    public async Task Accusing_too_early_says_so_and_does_not_use_the_accusation_up()
    {
        var tutorial = Load("en_GB");
        using var session = tutorial.StartSession(new ManualClock());
        await Solve(session, tutorial, "slot1", "slot2", "slot3");

        var early = await session.AccuseAsync("samir", "He owed the moneylender and lied about the hall.", CancellationToken.None);

        Assert.Equal(AccusationStatus.TooEarly, early.Status);
        Assert.Null(early.Debrief);
        Assert.False(session.AccusationMade);
        await Solve(session, tutorial, "slot4");
        Assert.Equal(AccusationStatus.Judged, (await session.AccuseAsync("samir", "He owed the moneylender.", CancellationToken.None)).Status);
    }

    private static TheoryData<string, string, string> Killers()
    {
        var data = new TheoryData<string, string, string>();
        foreach (var caseId in TutorialContent.CaseIds)
        {
            foreach (var locale in Locales.All)
            {
                data.Add(caseId, locale.Code, "samir");
                data.Add(caseId, locale.Code, "gamal");
            }
        }

        return data;
    }

    private static TheoryData<string, string> CaseLocales()
    {
        var data = new TheoryData<string, string>();
        foreach (var caseId in TutorialContent.CaseIds)
        {
            foreach (var locale in Locales.All)
            {
                data.Add(caseId, locale.Code);
            }
        }

        return data;
    }

    private static TheoryData<string, string> CaseKillers()
    {
        var data = new TheoryData<string, string>();
        foreach (var caseId in TutorialContent.CaseIds)
        {
            data.Add(caseId, "samir");
            data.Add(caseId, "gamal");
        }

        return data;
    }

    private static InvestigationSession Offline(TutorialCase tutorial) =>
        new(tutorial.Case, tutorial.Template, tutorial.Compiled, new ThrowingChatModel(), tutorial.Judge, null, new ManualClock());

    private static async Task Solve(InvestigationSession session, TutorialCase tutorial, params string[] slotIds)
    {
        foreach (var slotId in slotIds)
        {
            var slot = tutorial.Case.Slots.Single(s => s.SlotId == slotId);
            Assert.Equal(VerdictKind.Correct, (await session.SubmitAnswerAsync(slotId, slot.Original.ReferenceAnswer, CancellationToken.None)).Verdict!.Kind);
            session.Update(0.1);
        }
    }

    private static string Ask(InvestigationSession session, string npcId, string questionId)
    {
        string? answer = null;
        void Heard(ConversationMessage message)
        {
            if (message.Command.SenderId == npcId && message.Command.Payload is MessagePayload.Answer a)
            {
                answer = a.AnswerId;
            }
        }

        session.PlayerHeard += Heard;
        try
        {
            Assert.NotEqual(CommandStatus.Rejected, session.Ask(npcId, questionId).Status);
            for (var i = 0; i < 4 && answer is null; i++)
            {
                session.Update(0.1);
            }
        }
        finally
        {
            session.PlayerHeard -= Heard;
        }

        return answer ?? throw new InvalidOperationException($"{npcId} did not answer {questionId}.");
    }

    private static TutorialCase Load(string locale) => TutorialContent.Load(locale);

    private static string Read(string path) => File.ReadAllText(Path.Combine(RepoPaths.Root, "game", "content", path));

    private sealed class ThrowingChatModel : IChatModel
    {
        public int Calls { get; private set; }

        public Task<ChatResult> CompleteAsync(ChatRequest request, CancellationToken cancellationToken)
        {
            Calls++;
            throw new InvalidOperationException("The tutorial must make no model calls.");
        }
    }

    private sealed class Strings : ILineText
    {
        public string Resolve(string lineId, string locale) => $"[PLACEHOLDER {lineId}]";
    }
}
