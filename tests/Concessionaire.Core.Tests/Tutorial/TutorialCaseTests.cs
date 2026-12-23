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
        Assert.Equal("Samir Dawoud", tutorial.DisplayName("samir", "fr"));
        Assert.Equal("سمير داود", tutorial.DisplayName("samir", "ar_EG"));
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
            Assert.Equal(VerdictKind.Correct, StaticLearningJudge.Classify(judge, slot.Original, slot.Original.ReferenceAnswer));
            Assert.Equal(VerdictKind.Correct, StaticLearningJudge.Classify(judge, slot.Remedial, slot.Remedial.ReferenceAnswer));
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
                    Assert.NotEqual(VerdictKind.Correct, StaticLearningJudge.Classify(judge, puzzle, string.Join(" ", puzzle.Items)));
                }

                Assert.NotEqual(VerdictKind.Correct, StaticLearningJudge.Classify(judge, puzzle, puzzle.PropText));
                Assert.Equal(VerdictKind.Misconception, StaticLearningJudge.Classify(judge, puzzle, puzzle.Question));
                Assert.Equal(VerdictKind.Misconception, StaticLearningJudge.Classify(judge, puzzle, "I have no idea."));
            }
        }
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
        var judge = tutorial.JudgeContent.Slots.Single(s => s.IdeaId == tutorial.Case.Slots.Single(slot => slot.SlotId == "slot5").IdeaId);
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
            tutorial.Case, tutorial.Template, tutorial.Compiled, model, tutorial.Judge, new ManualClock());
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
                    line.Answer)));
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
        new(tutorial.Case, tutorial.Template, tutorial.Compiled, new ThrowingChatModel(), tutorial.Judge, new ManualClock());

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
