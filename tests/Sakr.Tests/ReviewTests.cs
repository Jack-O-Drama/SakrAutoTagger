using Sakr.Classification;
using Sakr.Project;
using Sakr.Review;

public sealed class KeywordChoiceTests
{
    private static KeywordChoice Click(KeywordChoice choice, params string[] names) => names.Aggregate(choice, (c, name) => c.Toggle(SakrCatalog.Named(name)));

    public void ChangingTheBaseKeepsTheTags() =>
        Check.Equal("topCleavage, topTagTankTop, topTagTight", Click(KeywordChoice.None, "topFull", "topTagTight", "topTagTankTop", "topCleavage").ToString(), "troca de base");

    public void RemovingTheBaseRemovesItsTagsOnly() =>
        Check.Equal("pantsLong, pantsTagTight", Click(KeywordChoice.None, "topFull", "topTagTight", "pantsLong", "pantsTagTight", "topFull").ToString(), "tira o top inteiro");

    public void TagsNeedTheirBase()
    {
        Check.Equal(KeywordChoice.None, Click(KeywordChoice.None, "topTagTight"), "tag sozinha não entra");
        Check.True(!KeywordChoice.None.CanToggle(SakrCatalog.Named("topTagTight")), "e a tela sabe disso");
        Check.Throws<ArgumentException>(() => KeywordChoice.Of(["topTagTight"]), "arquivo com tag sozinha");
        Check.Throws<ArgumentException>(() => KeywordChoice.Of(["topFull", "topCleavage"]), "arquivo com duas bases");
    }

    /// Qualquer sequência de cliques resulta em algo que o SAKR entende.
    public void NoSequenceOfClicksIsInvalid()
    {
        var random = new Random(7);
        var choice = KeywordChoice.None;
        for (int i = 0; i < 20000; i++)
        {
            choice = choice.Toggle(SakrCatalog.All[random.Next(SakrCatalog.All.Count)]);
            Check.Equal(choice, KeywordChoice.Of(choice.Names), "escolha válida");
        }
    }
}

public sealed class ReviewJournalTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "sakr-teste-" + Guid.NewGuid().ToString("N"));
    private string File => Path.Combine(_folder, "decisoes.jsonl");
    private static Decision Approve(string garment, params string[] names) => new(garment, ReviewStatus.Approved, KeywordChoice.Of(names), "marca", ["topFull"], DateTimeOffset.Now);
    private static string State(ReviewJournal journal) => string.Join(" ", journal.Current.OrderBy(d => d.Garment).Select(d => $"{d.Garment}={d.Choice}"));
    public void Dispose() { if (Directory.Exists(_folder)) Directory.Delete(_folder, true); }

    public void UndoAndRedoSurviveReopening()
    {
        using (var journal = new ReviewJournal(File))
        {
            journal.Record(Approve("a", "topFull"));
            journal.Record(Approve("a", "topCleavage"));
            journal.Record([Approve("a", "braNormal"), Approve("b", "pantsLong")]);
            Check.Equal("a=braNormal b=pantsLong", State(journal), "três ações");
            Check.Equal("a,b", string.Join(',', journal.Undo()), "desfaz a importação inteira");
            Check.Equal("a=topCleavage", State(journal), "volta a anterior");
            journal.Undo();
        }
        using (var journal = new ReviewJournal(File))
        {
            Check.Equal("a=topFull", State(journal), "depois de reabrir");
            journal.Redo();
            journal.Redo();
            Check.Equal("a=braNormal b=pantsLong", State(journal), "refaz na ordem certa");
            journal.Undo();
            journal.Record(Approve("c", "skirtMini"));
            Check.True(!journal.CanRedo, "decisão nova descarta o refazer");
            journal.Undo(); journal.Undo(); journal.Undo();
            Check.True(!journal.CanUndo && journal.Current.Count == 0 && journal.Undo().Count == 0, "desfaz até o começo");
        }
        using var last = new ReviewJournal(File);
        Check.Equal(0, last.Unreadable, "nenhuma linha perdida");
    }

    public void PowerLossOnlyLosesTheLineBeingWritten()
    {
        using (var journal = new ReviewJournal(File)) { journal.Record(Approve("a", "topFull")); journal.Record(Approve("b", "pantsLong")); }
        var bytes = System.IO.File.ReadAllBytes(File);
        System.IO.File.WriteAllBytes(File, bytes[..^20]);
        using (var journal = new ReviewJournal(File))
        {
            Check.Equal("a=topFull", State(journal), "a primeira continua");
            Check.Equal(1, journal.Unreadable, "a cortada é contada");
            journal.Record(Approve("c", "skirtMini"));
        }
        using var again = new ReviewJournal(File);
        Check.Equal("a=topFull c=skirtMini", State(again), "a linha nova não gruda na cortada");
    }

    public void OnlyOneWindowWritesAtATime()
    {
        // Só o Windows recusa a segunda abertura. É onde o programa roda.
        if (!OperatingSystem.IsWindows()) return;
        using var first = new ReviewJournal(File);
        Check.Throws<IOException>(() => new ReviewJournal(File), "segunda janela");
    }

    public void KeepsWhatThePersonSaw()
    {
        using (var journal = new ReviewJournal(File)) journal.Record(Approve("a", "topFull") with { Source = "rotulagem", Status = ReviewStatus.Edited });
        using var again = new ReviewJournal(File);
        Check.Equal("marca|topFull|rotulagem|Edited", $"{again.Find("a")!.Fingerprint}|{again.Find("a")!.Suggested[0]}|{again.Find("a")!.Source}|{again.Find("a")!.Status}", "campos");
        Check.True(again.Find("b") is null, "roupa sem decisão");
    }
}

public sealed class LabelImportTests
{
    private static LabelFile Read(string answers, string format = "rotulos-sakr-1") =>
        LabelFile.Read(System.Text.Encoding.UTF8.GetBytes($"{{\"formato\":\"{format}\",\"respostas\":{{{answers}}}}}"));
    private static string Answer(string code, string yes, string doubt = "", bool none = false, bool broken = false) =>
        $"\"{code}\":{{\"sim\":[{yes}],\"duvida\":[{doubt}],\"nenhuma\":{(none ? "true" : "false")},\"quebrada\":{(broken ? "true" : "false")},\"em\":\"2026-12-15T23:43:55.000Z\"}}";

    public void ReadsTheLabelingScreenFile()
    {
        var file = Read(string.Join(',', Answer("a", "\"topFull\",\"topTagTight\""), Answer("a#2", "\"topCleavage\""), Answer("b", "", none: true), Answer("c", "\"pantsLong\"", "\"pantsTagTight\""),
            Answer("d", "\"topFull\"", broken: true), Answer("e", "\"topTagTight\""), Answer("f", "")));
        Check.Equal("a=topFull, topTagTight;b=;c=pantsLong", string.Join(';', file.Labels.Select(l => $"{l.Code}={l.Choice}")), "respostas");
        Check.Equal("c", string.Join(',', file.Doubtful), "com dúvida");
        Check.Equal(3, file.Skipped, "quebrada, tag sem base e em branco");
    }

    public void OtherFilesAreRefused()
    {
        Check.Throws<InvalidDataException>(() => Read("", "outro"), "outro formato");
        Check.Throws<InvalidDataException>(() => LabelFile.Read("nada"u8.ToArray()), "não é JSON");
        Check.Throws<InvalidDataException>(() => LabelFile.Read("[]"u8.ToArray()), "outro JSON");
    }
}

public sealed class ReadableTextTests
{
    public void InternalNamesBecomeScreenNames()
    {
        Check.Equal("Avalie Top Side boob.", KeywordText.Readable("Avalie topTagSideBoob."), "uma");
        Check.Equal("Pode ser (Calcinha Normal ou Calcinha Thong).", KeywordText.Readable("Pode ser (pantyNormal ou pantyThong)."), "duas");
        Check.Equal("Nada a ver com iPhone.", KeywordText.Readable("Nada a ver com iPhone."), "outras palavras ficam");
    }
}
