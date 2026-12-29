using System;
using System.Linq;
using Concessionaire.Core.Investigation;
using Concessionaire.Core.Seam;
using Xunit;

namespace Concessionaire.Core.Tests.Investigation;

public sealed class ConversationTranscriptTests
{
    private static readonly Guid Conversation = Guid.NewGuid();

    [Fact]
    public void Speech_questions_and_answers_become_lines_with_their_text()
    {
        var transcript = new ConversationTranscript(id => $"<{id}>");

        transcript.Add(Message(1, "player", "nawal", new MessagePayload.Ask("q.nawal.night")));
        transcript.Add(Message(2, "nawal", "player", new MessagePayload.Answer("q.nawal.night", "a.nawal.night")));
        transcript.Add(Message(3, "player", "gamal", new MessagePayload.Say("Where were you?", "en_GB")));

        Assert.Equal(
            [
                new TranscriptLine("player", TranscriptKind.Question, "<q.nawal.night>"),
                new TranscriptLine("nawal", TranscriptKind.Answer, "<a.nawal.night>"),
                new TranscriptLine("player", TranscriptKind.Speech, "Where were you?"),
            ],
            transcript.Lines);
    }

    [Fact]
    public void Observations_are_left_out_and_a_message_is_added_once()
    {
        var transcript = new ConversationTranscript(id => id);
        var said = Message(1, "gamal", "player", new MessagePayload.Say("Good evening.", "en_GB"));

        Assert.NotNull(transcript.Add(said));
        Assert.Null(transcript.Add(said));
        Assert.Null(transcript.Add(Message(2, "samir", null, MessagePayload.Observe.Seen("samir", "sat down"))));

        Assert.Single(transcript.Lines);
    }

    [Fact]
    public void An_agent_is_awaited_from_being_addressed_until_it_speaks_or_passes()
    {
        var transcript = new ConversationTranscript(id => id);

        transcript.Expect("gamal");
        transcript.Expect("samir");
        Assert.True(transcript.IsAwaiting("gamal"));
        Assert.Equal(["gamal", "samir"], transcript.Awaiting);

        transcript.Add(Message(1, "gamal", "player", new MessagePayload.Say("I was upstairs.", "en_GB")));
        Assert.False(transcript.IsAwaiting("gamal"));

        var pass = transcript.Add(Message(2, "samir", null, new MessagePayload.Pass()));
        Assert.Equal(new TranscriptLine("samir", TranscriptKind.Silence, string.Empty), pass);
        Assert.Empty(transcript.Awaiting);
    }

    [Fact]
    public void Authored_lines_follow_the_language_and_free_speech_stays_as_it_was_said()
    {
        var locale = "en_GB";
        var transcript = new ConversationTranscript(id => $"{locale} {id}");
        transcript.Add(Message(1, "player", "nawal", new MessagePayload.Ask("q.nawal.night")));
        transcript.Add(Message(2, "nawal", "player", new MessagePayload.Answer("q.nawal.night", "a.nawal.night")));
        transcript.Add(Message(3, "gamal", "player", new MessagePayload.Say("I was downstairs.", "en_GB")));
        transcript.Expect("gamal");
        transcript.LeaveUnanswered();

        locale = "fr";

        Assert.Equal(["fr q.nawal.night", "fr a.nawal.night", "I was downstairs.", ""], transcript.Lines.Select(l => l.Text));
        Assert.Equal(TranscriptKind.Unanswered, transcript.Lines[^1].Kind);
    }

    [Fact]
    public void Release_stops_waiting_without_a_line()
    {
        var transcript = new ConversationTranscript(id => id);
        transcript.Expect("gamal");

        transcript.Release("gamal");

        Assert.Empty(transcript.Awaiting);
        Assert.Empty(transcript.Lines);
    }

    [Fact]
    public void Leaving_before_a_reply_leaves_a_line_for_each_awaited_agent()
    {
        var transcript = new ConversationTranscript(id => id);
        transcript.Add(Message(1, "player", "gamal", new MessagePayload.Say("Where were you?", "en_GB")));
        transcript.Expect("gamal");

        var lines = transcript.LeaveUnanswered();

        Assert.Equal([new TranscriptLine("gamal", TranscriptKind.Unanswered, string.Empty)], lines);
        Assert.Equal(TranscriptKind.Unanswered, transcript.Lines[^1].Kind);
        Assert.Empty(transcript.Awaiting);
        Assert.Empty(transcript.LeaveUnanswered());
    }

    private static ConversationMessage Message(long sequence, string sender, string? to, MessagePayload payload) =>
        new(sequence, new SendCommand(Guid.NewGuid(), Conversation, sender, to, payload));
}
