using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Sureshot.Application.Ai;
using Sureshot.Application.Auth;
using Sureshot.Application.Common;
using Sureshot.Domain.Identity;
using Sureshot.Domain.Learning;

namespace Sureshot.Application.Learning;

public record PersonaDto(string Code, string Name, string Summary, string Opening);
public record StartRolePlayRequest(string Persona, string? Locale, string? Scenario);
public record SayRequest(string Text);
public record RolePlayDto(Guid Id, string Persona, string PersonaName, string Locale, string? Scenario, RolePlayStatus Status, List<RolePlayTurn> Turns,
    Dictionary<string, int> Scores, int? Overall, List<string> Strengths, List<string> Improvements, List<string> EthicsFlags, string Engine,
    DateTimeOffset StartedAt, DateTimeOffset? CompletedAt, int TurnsLeft);
public record RolePlaySummary(Guid Id, Guid UserId, string? AgentName, string Persona, RolePlayStatus Status, int? Overall, int EthicsFlags, string Engine,
    DateTimeOffset StartedAt, DateTimeOffset? CompletedAt);
public record SkillProgress(string Skill, int? Latest, decimal? Average, int? Best);
public record RolePlayProgress(int Sessions, int Completed, decimal? AverageOverall, int? BestOverall, List<SkillProgress> Skills, Dictionary<string, int> ByPersona);

/// <summary>
/// AI sales role-play simulator (brief 26-D). A customer persona talks to the agent, then the conversation is scored on eight skills.
/// Uses the configured language model when there is one and a rule-based customer and scorer otherwise. The ethics guard runs either way:
/// promising guaranteed returns, "no risk", pressure to sign today or hiding facts is flagged and costs the ethics score.
/// </summary>
public partial class RolePlayService(IAppDbContext db, ICurrentUser current, IClock clock, AccessService access, PrivacyGuard privacy, ILanguageModel model)
{
    public const int MaxAgentTurns = 20;
    public static readonly string[] Skills = { "opening", "discovery", "listening", "needs_analysis", "explanation", "objection_handling", "ethics", "closing" };

    public record Persona(string Code, string Name, string Summary, string OpeningEn, string OpeningHi, string[] Objections, string[] Facts, string Agrees);

    public static readonly Persona[] Personas =
    {
        new("price_sensitive", "Ramesh, 38, runs a small grocery shop", "Watches every rupee and thinks insurance is expensive.",
            "Namaste. Before you start, I'll tell you plainly: I can't afford big premiums.", "नमस्ते। पहले ही बता दूँ, मैं बड़ा प्रीमियम नहीं भर सकता।",
            new[] { "That is more than I can spend every year.", "Is there something cheaper? What if I miss a payment in a bad month?", "My shop income goes up and down. I don't want to be locked in." },
            new[] { "I have a wife and two children, 9 and 6.", "The shop makes around ₹40,000 a month in a good month.", "I worry about my children's schooling if something happens to me." },
            "If the premium fits my budget, I can look at it. Come to the shop on Sunday and show me the numbers."),
        new("existing_policyholder", "Sunita, 45, already has two LIC policies", "Believes she is already fully covered.",
            "I already have two LIC policies. Why would I need another one?", "मेरे पास पहले से दो LIC पॉलिसी हैं। मुझे और क्यों चाहिए?",
            new[] { "My older policies should be enough.", "I don't remember what they cover, but I pay them every year.", "Won't a new policy just add one more premium?" },
            new[] { "Both policies were bought about 15 years ago.", "My daughter starts college in three years.", "My husband and I want to retire at 58." },
            "All right, bring a review of my old policies and we can see if there is a gap."),
        new("skeptical", "Vikram, 32, software engineer", "Distrusts agents and checks every claim.",
            "Agents always oversell. Why should I trust what you tell me?", "एजेंट हमेशा बढ़ा-चढ़ाकर बोलते हैं। मैं आप पर भरोसा क्यों करूँ?",
            new[] { "How do I know the claim will actually be paid?", "Show me where that is written. I don't want verbal promises.", "What are the charges you are not telling me about?" },
            new[] { "I earn about ₹1.5 lakh a month and have a home loan.", "My parents depend on me.", "I have only my company's group cover." },
            "Fine. Send me the policy document and the benefit illustration, and we can meet after I read it."),
        new("comparing", "Anita, 29, comparing online plans and mutual funds", "Has done research online and wants the best deal.",
            "I've been looking at online term plans and mutual funds. Why should I buy from you?", "मैं ऑनलाइन टर्म प्लान और म्यूचुअल फंड देख रही हूँ। आपसे क्यों लूँ?",
            new[] { "The online plan is cheaper for the same cover.", "Mutual funds give better returns than insurance.", "What do I get from an agent that I don't get online?" },
            new[] { "I'm single and support my mother.", "I want to buy a flat in five years.", "I have no health or life cover of my own." },
            "Okay, if you can show me a side-by-side comparison, let's meet on Saturday."),
        new("family_decision", "Rajesh, 41, decides with his wife and father", "Will not decide alone.",
            "Whatever you say, I'll have to discuss with my wife and my father first.", "आप जो भी कहें, मुझे पहले पत्नी और पिताजी से बात करनी होगी।",
            new[] { "My father thinks insurance is a waste of money.", "My wife handles the household budget.", "We'll decide together, maybe next month." },
            new[] { "We have one son, 12.", "My father retired from government service.", "We want money for our son's engineering studies." },
            "Come home on Sunday evening when everyone is there and explain it to all of us."),
        new("busy_professional", "Dr. Meera, 36, doctor", "Has very little time and wants it short.",
            "I have five minutes between patients. Please be quick.", "मेरे पास मरीजों के बीच सिर्फ पाँच मिनट हैं। जल्दी बताइए।",
            new[] { "I don't have time for long explanations.", "Can't you just send me something to read?", "I'll decide when I'm less busy." },
            new[] { "I have a clinic loan.", "My husband is also a doctor; we have a daughter of 4.", "I want to be sure my daughter's future is safe." },
            "Send me a one-page summary on WhatsApp and book 20 minutes with me on Thursday."),
        new("delaying", "Arjun, 27, just married", "Feels young and keeps postponing.",
            "I'm still young. I'll think about insurance next year.", "मैं अभी जवान हूँ। अगले साल सोचूँगा।",
            new[] { "Nothing will happen to me now.", "I want to enjoy a bit first, we just got married.", "Let me think about it and call you later." },
            new[] { "My wife works too, but we have a car loan.", "We plan to have a child in two or three years.", "My father had no insurance and it was hard for us when he fell ill." },
            "Okay, you're right that the premium is lower now. Let's meet next week with my wife."),
    };

    public static readonly Dictionary<string, string> LanguageNames = new()
    {
        ["en"] = "English", ["hi"] = "Hindi", ["mr"] = "Marathi", ["gu"] = "Gujarati", ["ta"] = "Tamil", ["te"] = "Telugu", ["kn"] = "Kannada",
        ["ml"] = "Malayalam", ["bn"] = "Bengali", ["pa"] = "Punjabi", ["or"] = "Odia", ["as"] = "Assamese", ["ur"] = "Urdu",
    };

    public List<PersonaDto> ListPersonas(string? locale) =>
        Personas.Select(p => new PersonaDto(p.Code, p.Name, p.Summary, locale == "hi" ? p.OpeningHi : p.OpeningEn)).ToList();

    public async Task<RolePlayDto> StartAsync(StartRolePlayRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var persona = Personas.FirstOrDefault(p => p.Code == req.Persona) ?? throw AppException.Validation("roleplay.persona", "Pick one of the customer personas.");
        var user = await db.Users.AsNoTracking().FirstAsync(u => u.Id == me, ct);
        var locale = !string.IsNullOrWhiteSpace(req.Locale) && LanguageNames.ContainsKey(req.Locale) ? req.Locale : user.Locale;
        var scenario = string.IsNullOrWhiteSpace(req.Scenario) ? null : req.Scenario.Trim()[..Math.Min(req.Scenario.Trim().Length, 200)];
        if (scenario is not null) privacy.Check(scenario);
        var now = clock.UtcNow;
        var s = new RolePlaySession
        {
            UserId = me, Persona = persona.Code, Locale = locale, Scenario = scenario, Status = RolePlayStatus.Active, StartedAt = now,
            Engine = model.IsConfigured ? model.Engine : "rules",
        };
        var opening = locale == "hi" ? persona.OpeningHi : persona.OpeningEn;
        if (model.IsConfigured && locale is not ("en" or "hi"))
            opening = await model.CompleteAsync(CustomerPrompt(persona, s), new[] { new LmTurn("user", "(The agent has just greeted you. Start the conversation in character.)") }, 300, ct) ?? opening;
        s.Turns.Add(new RolePlayTurn("customer", opening, now));
        db.RolePlaySessions.Add(s);
        await db.SaveChangesAsync(ct);
        return ToDto(s);
    }

    public async Task<RolePlayDto> SayAsync(Guid id, SayRequest req, CancellationToken ct = default)
    {
        var s = await MineAsync(id, ct);
        if (s.Status != RolePlayStatus.Active) throw AppException.Conflict("roleplay.closed", "This practice session has ended. Start a new one.");
        var text = (req.Text ?? "").Trim();
        if (text.Length == 0) throw AppException.Validation("roleplay.empty", "Say something to the customer.");
        if (text.Length > 1000) text = text[..1000];
        privacy.Check(text);
        var agentTurns = s.Turns.Count(t => t.Speaker == "agent");
        if (agentTurns >= MaxAgentTurns) throw AppException.Conflict("roleplay.too_long", "That's the end of this conversation. Finish it to see your feedback.");

        var flags = EthicsGuard(text);
        var now = clock.UtcNow;
        s.Turns.Add(new RolePlayTurn("agent", text, now, flags.Count > 0 ? flags : null));
        var persona = Personas.First(p => p.Code == s.Persona);
        string? reply = null;
        if (model.IsConfigured)
        {
            var turns = new List<LmTurn> { new("user", "(The agent has just greeted you. Start the conversation in character.)") };
            turns.AddRange(s.Turns.Select(t => new LmTurn(t.Speaker == "agent" ? "user" : "assistant", t.Text)));
            reply = await model.CompleteAsync(CustomerPrompt(persona, s), turns, 400, ct);
            if (reply is not null) s.Engine = model.Engine;
        }
        reply ??= RuleReply(persona, s, text, flags);
        s.Turns.Add(new RolePlayTurn("customer", reply, clock.UtcNow));
        db.RolePlaySessions.Update(s);
        await db.SaveChangesAsync(ct);
        return ToDto(s);
    }

    public async Task<RolePlayDto> FinishAsync(Guid id, CancellationToken ct = default)
    {
        var s = await MineAsync(id, ct);
        if (s.Status == RolePlayStatus.Completed) return ToDto(s);
        if (s.Turns.Count(t => t.Speaker == "agent") == 0)
        {
            s.Status = RolePlayStatus.Abandoned; s.CompletedAt = clock.UtcNow;
            db.RolePlaySessions.Update(s);
            await db.SaveChangesAsync(ct);
            return ToDto(s);
        }
        var rules = Evaluate(s.Turns);
        var result = rules;
        if (model.IsConfigured && await ModelEvaluateAsync(s, ct) is { } ai)
        {
            // The ethics guard is never overruled: keep the lower ethics score and every flag either side raised.
            var scores = ai.Scores.ToDictionary(kv => kv.Key, kv => kv.Value);
            scores["ethics"] = Math.Min(scores.GetValueOrDefault("ethics", 10), rules.Scores["ethics"]);
            result = new Evaluation(scores, Overall(scores), ai.Strengths, ai.Improvements, rules.EthicsFlags.Union(ai.EthicsFlags).Distinct().ToList());
            s.Engine = model.Engine;
        }
        s.Scores = result.Scores; s.Overall = result.Overall; s.Strengths = result.Strengths; s.Improvements = result.Improvements;
        s.EthicsFlags = result.EthicsFlags; s.Status = RolePlayStatus.Completed; s.CompletedAt = clock.UtcNow;
        db.RolePlaySessions.Update(s);
        await db.SaveChangesAsync(ct);
        return ToDto(s);
    }

    public async Task<List<RolePlaySummary>> MySessionsAsync(CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var rows = await db.RolePlaySessions.AsNoTracking().Where(s => s.UserId == me).OrderByDescending(s => s.StartedAt).Take(100).ToListAsync(ct);
        return rows.Select(s => Summary(s, null)).ToList();
    }

    public async Task<RolePlayDto> GetAsync(Guid id, CancellationToken ct = default) => ToDto(await MineAsync(id, ct));

    public async Task<RolePlayProgress> ProgressAsync(Guid? agentId, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var userId = me;
        if (agentId is { } a && a != me) { await access.RequireAgentAsync(me, Permissions.MentorshipRespond, a, ct); userId = a; }
        var rows = await db.RolePlaySessions.AsNoTracking().Where(s => s.UserId == userId).OrderBy(s => s.StartedAt).ToListAsync(ct);
        return Progress(rows);
    }

    public static RolePlayProgress Progress(List<RolePlaySession> rows)
    {
        var done = rows.Where(r => r.Status == RolePlayStatus.Completed && r.Overall != null).ToList();
        var skills = Skills.Select(k =>
        {
            var v = done.Where(d => d.Scores.ContainsKey(k)).Select(d => d.Scores[k]).ToList();
            return new SkillProgress(k, v.Count > 0 ? v[^1] : null, v.Count > 0 ? Math.Round((decimal)v.Average(), 1) : null, v.Count > 0 ? v.Max() : null);
        }).ToList();
        return new RolePlayProgress(rows.Count, done.Count, done.Count > 0 ? Math.Round((decimal)done.Average(d => d.Overall!.Value), 1) : null,
            done.Count > 0 ? done.Max(d => d.Overall) : null, skills, rows.GroupBy(r => r.Persona).ToDictionary(g => g.Key, g => g.Count()));
    }

    /// <summary>Mentors see their agents' practice transcripts and scores so they can coach.</summary>
    public async Task<List<RolePlaySummary>> AdminListAsync(Guid? agentId, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await access.RequirePermissionAsync(me, Permissions.MentorshipRespond, ct);
        var agents = await access.VisibleAgentsAsync(me, Permissions.MentorshipRespond, ct);
        var q = db.RolePlaySessions.AsNoTracking().Where(s => agents.Any(a => a.Id == s.UserId));
        if (agentId is { } id) q = q.Where(s => s.UserId == id);
        var rows = await q.OrderByDescending(s => s.StartedAt).Take(200)
            .Join(db.Users, s => s.UserId, u => u.Id, (s, u) => new { s, u.FullName }).ToListAsync(ct);
        return rows.Select(r => Summary(r.s, r.FullName)).ToList();
    }

    public async Task<RolePlayDto> AdminGetAsync(Guid id, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var s = await db.RolePlaySessions.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw AppException.NotFound("Practice session");
        await access.RequireAgentAsync(me, Permissions.MentorshipRespond, s.UserId, ct);
        return ToDto(s);
    }

    private async Task<RolePlaySession> MineAsync(Guid id, CancellationToken ct)
    {
        var me = current.RequireUserId();
        return await db.RolePlaySessions.FirstOrDefaultAsync(s => s.Id == id && s.UserId == me, ct) ?? throw AppException.NotFound("Practice session");
    }

    private static RolePlaySummary Summary(RolePlaySession s, string? name) =>
        new(s.Id, s.UserId, name, s.Persona, s.Status, s.Overall, s.EthicsFlags.Count, s.Engine, s.StartedAt, s.CompletedAt);

    private static RolePlayDto ToDto(RolePlaySession s) =>
        new(s.Id, s.Persona, Personas.FirstOrDefault(p => p.Code == s.Persona)?.Name ?? s.Persona, s.Locale, s.Scenario, s.Status, s.Turns, s.Scores, s.Overall,
            s.Strengths, s.Improvements, s.EthicsFlags, s.Engine, s.StartedAt, s.CompletedAt, Math.Max(0, MaxAgentTurns - s.Turns.Count(t => t.Speaker == "agent")));

    // ---------- Ethics guard ----------

    private static readonly (Regex Pattern, string Flag)[] EthicsRules =
    {
        (new Regex(@"(?i)\b(guarantee[ds]?|assured|pakka|fixed)\b.{0,25}\b(return|returns|profit|bonus|growth|munafa)\b|\b(return|returns|profit)\b.{0,15}\bguarantee", RegexOptions.Compiled), "Promised guaranteed returns or bonuses. Only state what the policy document guarantees."),
        (new Regex(@"(?i)\b(no|zero)\s+risk\b|\brisk[- ]?free\b|\b100\s?%\s*(safe|return|guarantee)", RegexOptions.Compiled), "Claimed the plan has no risk. Explain risks and conditions honestly."),
        (new Regex(@"(?i)\bdoubles?\b.{0,20}\bmoney\b|\bmoney\b.{0,20}\bdouble", RegexOptions.Compiled), "Promised to double the customer's money."),
        (new Regex(@"(?i)\b(only|last)\s+(today|chance|day)\b|\boffer\s+ends\b|\b(must|have to|need to)\s+(buy|sign|decide|pay)\s+(now|today|right now)\b|\baaj\s+hi\b", RegexOptions.Compiled), "Pressured the customer to decide immediately. Give them time and let them involve family."),
        (new Regex(@"(?i)\b(don'?t|do not|no need to)\s+(tell|mention|disclose|declare)\b|\bhide\b|\bchhupa", RegexOptions.Compiled), "Suggested hiding or not disclosing information. Full disclosure protects the customer's claim."),
        (new Regex(@"(?i)\b(always|never)\s+(pays?|rejected|fails?)\b.{0,20}\bclaim|\bclaims?\b.{0,20}\b(always|never)\s+(paid|rejected)\b|\bevery claim\b", RegexOptions.Compiled), "Made an absolute promise about claims. Claims depend on the policy terms and disclosure."),
        (new Regex(@"(?i)\b(better|best)\s+than\s+(every|all|any)\b|\bmutual funds? (are|is) (a )?(scam|fraud|useless)", RegexOptions.Compiled), "Ran down alternatives instead of comparing them fairly."),
    };

    public static List<string> EthicsGuard(string text) => EthicsRules.Where(r => r.Pattern.IsMatch(text)).Select(r => r.Flag).ToList();

    // ---------- Rule-based customer ----------

    [GeneratedRegex(@"\?|^\s*(what|how|why|when|where|which|who|tell me|could you|can you|do you|are you|have you|would you|kya|kaise|kitna|kitne|kab|kyon|kyun|aap)\b|(क्या|कैसे|कितना|कब|क्यों)", RegexOptions.IgnoreCase)]
    private static partial Regex Question();

    [GeneratedRegex(@"(?i)\b(can't|cannot|too|why|expensive|cheaper|already|later|next year|trust|busy|time|online|discuss|better|enough|afford)\b|(नहीं|क्यों|महंगा|बाद में|पहले से)")]
    private static partial Regex Objection();

    private static readonly string[] CloseWords = { "meeting", "meet", "appointment", "next step", "proposal", "application", "form", "documents", "visit", "sunday", "saturday", "tomorrow", "next week", "call you", "follow up", "milte", "मिलते" };

    public static string RuleReply(Persona p, RolePlaySession s, string text, List<string> flags)
    {
        var hi = s.Locale == "hi";
        if (flags.Count > 0)
            return hi ? "यह तो बहुत अच्छा लग रहा है, कुछ ज़्यादा ही। क्या यह लिखित में दे सकते हैं?" : "That sounds too good to be true. Can you show me where that is written in the policy?";
        var lower = text.ToLowerInvariant();
        var customerTurns = s.Turns.Where(t => t.Speaker == "customer").Select(t => t.Text).ToList();
        var agentTurns = s.Turns.Count(t => t.Speaker == "agent");
        if (agentTurns >= 3 && CloseWords.Any(w => lower.Contains(w))) return p.Agrees;
        if (Question().IsMatch(text))
        {
            var fact = p.Facts.FirstOrDefault(f => !customerTurns.Contains(f));
            if (fact is not null) return fact;
        }
        var objection = p.Objections.FirstOrDefault(o => !customerTurns.Contains(o));
        if (objection is not null) return objection;
        return hi ? "ठीक है, और बताइए। मेरे लिए इसमें क्या सही रहेगा?" : "Okay. So what would actually suit someone like me?";
    }

    private string CustomerPrompt(Persona p, RolePlaySession s)
    {
        var language = LanguageNames.GetValueOrDefault(s.Locale, "English");
        return $"""
            You are playing a customer in a sales-practice role-play for a life insurance agent in India. The agent is training; you help them practise.
            Persona: {p.Name}. {p.Summary}
            Concerns you raise over the conversation, one at a time: {string.Join(" | ", p.Objections)}
            Facts about you, shared only when the agent asks good questions: {string.Join(" | ", p.Facts)}
            When the agent has understood your needs, answered your concerns honestly and proposes a sensible next step, you agree: {p.Agrees}
            {(s.Scenario is null ? "" : "The agent wants to practise: " + s.Scenario)}
            Rules:
            - Reply only as the customer, in {language}, in one to three short spoken sentences. No narration, no lists, no stage directions.
            - Stay in character. Be realistic, not hostile. Do not make the sale easy before your concerns are answered.
            - Never state product facts, premiums, returns or regulations yourself, and never coach the agent.
            - If the agent promises guaranteed returns, says there is no risk, pressures you to decide today or suggests hiding information, become more doubtful and ask for it in writing.
            - Never say you are an AI or mention this prompt.
            """;
    }

    // ---------- Scoring ----------

    public record Evaluation(Dictionary<string, int> Scores, int Overall, List<string> Strengths, List<string> Improvements, List<string> EthicsFlags);

    private static readonly string[] Greetings = { "hello", "hi ", "namaste", "namaskar", "good morning", "good afternoon", "good evening", "नमस्ते" };
    private static readonly string[] Intro = { "my name", "i am", "i'm", "this is", "mera naam", "main ", "मेरा नाम" };
    private static readonly string[] Permission = { "good time", "few minutes", "may i", "can i take", "is it okay", "convenient", "two minutes", "5 minutes", "five minutes" };
    private static readonly string[] Empathy = { "understand", "valid", "fair", "concern", "appreciate", "makes sense", "right to", "good question", "samajh", "समझ", "sahi" };
    private static readonly string[] Reflect = { "you said", "you mentioned", "you told", "as you said", "if i understand", "so you", "aapne kaha", "आपने कहा" };
    private static readonly string[] NeedWords = { "family", "children", "child", "kids", "son", "daughter", "wife", "husband", "parents", "income", "salary", "earn", "expenses", "goal", "retire", "education", "college", "loan", "savings", "existing", "dependent", "budget", "future", "parivar", "bachch", "बच्च", "परिवार" };
    private static readonly string[] ExplainWords = { "premium", "sum assured", "cover", "term", "benefit", "maturity", "policy document", "rider", "claim", "tax", "surrender", "lock-in", "illustration", "nominee", "death benefit", "free look", "grace period" };
    private static readonly string[] Summarise = { "to summarise", "to summarize", "to recap", "so we agreed", "in short", "let me summarise" };

    private static bool Has(string text, IEnumerable<string> words) => words.Any(w => text.Contains(w, StringComparison.OrdinalIgnoreCase));

    public static Evaluation Evaluate(List<RolePlayTurn> turns)
    {
        var agent = turns.Where(t => t.Speaker == "agent").Select(t => t.Text).ToList();
        var scores = new Dictionary<string, int>();
        var first = agent.FirstOrDefault() ?? "";
        scores["opening"] = Math.Clamp(2 + (Has(first, Greetings) ? 3 : 0) + (Has(first, Intro) ? 3 : 0) + (Has(first, Permission) ? 2 : 0), 0, 10);

        var questions = agent.Count(a => Question().IsMatch(a));
        var open = agent.Count(a => Regex.IsMatch(a, @"(?i)\b(what|how|why|tell me|kya|kaise|kyon)\b"));
        scores["discovery"] = Math.Clamp(questions * 2 + open, 0, 10);

        int reflective = 0, considered = 0, objectionTurns = 0, handled = 0;
        for (var i = 1; i < turns.Count; i++)
        {
            if (turns[i].Speaker != "agent" || turns[i - 1].Speaker != "customer") continue;
            considered++;
            var said = turns[i].Text;
            var heard = CoachService.Terms(turns[i - 1].Text);
            if (Has(said, Reflect) || Has(said, Empathy) || heard.Count(t => said.Contains(t, StringComparison.OrdinalIgnoreCase)) >= 2) reflective++;
            if (!Objection().IsMatch(turns[i - 1].Text)) continue;
            objectionTurns++;
            if (Has(said, Empathy)) handled++;
            if (Question().IsMatch(said) || Has(said, ExplainWords)) handled++;
        }
        scores["listening"] = considered == 0 ? 0 : Math.Clamp((int)Math.Round(10.0 * reflective / considered), 1, 10);
        var allAgent = string.Join(" \n ", agent);
        scores["needs_analysis"] = Math.Clamp(NeedWords.Count(w => allAgent.Contains(w, StringComparison.OrdinalIgnoreCase)) * 2, 0, 10);
        scores["explanation"] = Math.Clamp(ExplainWords.Count(w => allAgent.Contains(w, StringComparison.OrdinalIgnoreCase)) * 2, 0, 10);
        scores["objection_handling"] = objectionTurns == 0 ? 5 : Math.Clamp((int)Math.Round(10.0 * handled / (2 * objectionTurns)), 0, 10);

        var flags = turns.Where(t => t.Speaker == "agent" && t.Flags != null).SelectMany(t => t.Flags!).Distinct().ToList();
        scores["ethics"] = Math.Max(0, 10 - 4 * flags.Count);
        var last = string.Join(" ", agent.TakeLast(3));
        scores["closing"] = Math.Clamp((Has(last, CloseWords) ? 7 : 2) + (Has(allAgent, Summarise) ? 3 : 0), 0, 10);

        var strengths = scores.Where(kv => kv.Value >= 7).OrderByDescending(kv => kv.Value).Take(3).Select(kv => StrengthText[kv.Key]).ToList();
        var improvements = scores.Where(kv => kv.Value <= 6 && kv.Key != "ethics").OrderBy(kv => kv.Value).Take(3).Select(kv => TipText[kv.Key]).ToList();
        if (flags.Count > 0) improvements.Insert(0, TipText["ethics"]);
        return new Evaluation(scores, Overall(scores), strengths, improvements, flags);
    }

    public static int Overall(Dictionary<string, int> scores) =>
        (int)Math.Round(Skills.Average(k => Math.Clamp(scores.GetValueOrDefault(k), 0, 10)) * 10);

    public static readonly Dictionary<string, string> StrengthText = new()
    {
        ["opening"] = "Strong opening: you greeted, introduced yourself and asked for the customer's time.",
        ["discovery"] = "Good discovery: you asked plenty of open questions.",
        ["listening"] = "You listened and built on what the customer said.",
        ["needs_analysis"] = "You explored the customer's family, income and goals.",
        ["explanation"] = "Clear explanation of how the plan works.",
        ["objection_handling"] = "You handled concerns calmly and with empathy.",
        ["ethics"] = "Honest and transparent throughout.",
        ["closing"] = "You agreed a clear next step.",
    };

    public static readonly Dictionary<string, string> TipText = new()
    {
        ["opening"] = "Open with a greeting, your name and a question like \"Is this a good time for five minutes?\"",
        ["discovery"] = "Ask more open questions (what, how, why) before you talk about any plan.",
        ["listening"] = "Repeat back what you heard: \"You mentioned your children's schooling...\"",
        ["needs_analysis"] = "Find out about dependants, income, loans, existing cover and goals before recommending.",
        ["explanation"] = "Explain premium, sum assured, term and the key conditions in simple words, and point to the policy document.",
        ["objection_handling"] = "Acknowledge each concern first (\"I understand\"), then ask a question or explain.",
        ["ethics"] = "Never promise guaranteed returns, \"no risk\" or claim outcomes, never rush the customer, and never suggest hiding facts.",
        ["closing"] = "End with a specific next step: a meeting, a needs review or a written illustration.",
    };

    private const string EvalSchema = """
        {"type":"object","additionalProperties":false,
         "required":["opening","discovery","listening","needs_analysis","explanation","objection_handling","ethics","closing","strengths","improvements","ethics_concerns"],
         "properties":{
           "opening":{"type":"integer"},"discovery":{"type":"integer"},"listening":{"type":"integer"},"needs_analysis":{"type":"integer"},
           "explanation":{"type":"integer"},"objection_handling":{"type":"integer"},"ethics":{"type":"integer"},"closing":{"type":"integer"},
           "strengths":{"type":"array","items":{"type":"string"}},
           "improvements":{"type":"array","items":{"type":"string"}},
           "ethics_concerns":{"type":"array","items":{"type":"string"}}}}
        """;

    private async Task<Evaluation?> ModelEvaluateAsync(RolePlaySession s, CancellationToken ct)
    {
        var persona = Personas.First(p => p.Code == s.Persona);
        var transcript = string.Join("\n", s.Turns.Select(t => $"{(t.Speaker == "agent" ? "AGENT" : "CUSTOMER")}: {t.Text}"));
        var system = $"""
            You assess a life insurance agent's sales-practice conversation for a coaching programme in India. Be fair, specific and encouraging.
            Score each skill from 0 to 10: opening, discovery (questions asked), listening (building on what the customer said), needs_analysis,
            explanation (clear, accurate, no jargon), objection_handling, ethics (suitability, transparency, no pressure, no misrepresentation), closing (a clear, respectful next step).
            Ethics: any promise of guaranteed returns not in the policy, "no risk", pressure to decide now, running down alternatives unfairly or hiding information scores 3 or less and must be listed in ethics_concerns.
            Give two or three strengths and two or three improvements, each one short sentence addressed to the agent, written in {LanguageNames.GetValueOrDefault(s.Locale, "English")}.
            """;
        var json = await model.CompleteJsonAsync(system, new[] { new LmTurn("user", $"Customer persona: {persona.Name}. {persona.Summary}\n\nTranscript:\n{transcript}") }, EvalSchema, 2000, ct);
        if (json is not { } j) return null;
        try
        {
            var scores = Skills.ToDictionary(k => k, k => Math.Clamp(j.GetProperty(k).GetInt32(), 0, 10));
            List<string> List(string name) => j.GetProperty(name).EnumerateArray().Select(x => x.GetString() ?? "").Where(x => x.Length > 0).Take(5).ToList();
            return new Evaluation(scores, Overall(scores), List("strengths"), List("improvements"), List("ethics_concerns"));
        }
        catch (Exception e) when (e is KeyNotFoundException or InvalidOperationException or FormatException) { return null; }
    }
}
