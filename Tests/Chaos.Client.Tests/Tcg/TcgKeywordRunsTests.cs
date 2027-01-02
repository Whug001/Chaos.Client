using Chaos.Client.ViewModel;
using FluentAssertions;

namespace Chaos.Client.Tests;

public sealed class TcgKeywordRunsTests
{
    [Test]
    public void Finds_each_keyword_with_its_position()
    {
        var runs = TcgKeywordRuns.Find("Flying, Ward. Draw a card.");

        runs.Should().Equal(new TcgKeywordRun(0, 6, "Flying"), new TcgKeywordRun(8, 4, "Ward"));
    }

    [Test]
    public void Two_word_keywords_are_one_run()
        => TcgKeywordRuns.Find("First Strike.").Should().Equal(new TcgKeywordRun(0, 12, "First Strike"));

    [Test]
    public void Lowercase_and_buried_words_are_not_keywords()
    {
        TcgKeywordRuns.Find("Give a creature flying.").Should().BeEmpty();
        TcgKeywordRuns.Find("Guardian of the Wardens.").Should().BeEmpty();
    }

    [Test]
    public void Empty_line_has_no_runs()
        => TcgKeywordRuns.Find(string.Empty).Should().BeEmpty();

    [Test]
    public void Phased_is_a_hoverable_term()
        => TcgKeywordRuns.Find("you become Phased.").Should().Equal(new TcgKeywordRun(11, 6, "Phased"));

    [Test]
    public void Split_keyword_reports_a_fragment_run_on_each_line()
    {
        var runs = TcgKeywordRuns.FindInLines(["has First", "Strike now"]);

        runs.Should().HaveCount(2);
        runs[0].Should().Equal(new TcgKeywordRun(4, 5, "First Strike"));
        runs[1].Should().Equal(new TcgKeywordRun(0, 6, "First Strike"));
    }

    [Test]
    public void Unsplit_keywords_are_unaffected()
    {
        var runs = TcgKeywordRuns.FindInLines(["Flying,", "Ward."]);

        runs[0].Should().Equal(new TcgKeywordRun(0, 6, "Flying"));
        runs[1].Should().Equal(new TcgKeywordRun(0, 4, "Ward"));
    }

    [Test]
    public void Adjacent_words_that_form_no_keyword_have_no_runs()
    {
        var runs = TcgKeywordRuns.FindInLines(["First", "Aid"]);

        runs[0].Should().BeEmpty();
        runs[1].Should().BeEmpty();
    }

    [Test]
    public void Split_keyword_still_needs_whole_words()
    {
        TcgKeywordRuns.FindInLines(["Firstborn", "Strike"])[1].Should().BeEmpty();
        TcgKeywordRuns.FindInLines(["First", "Strikes"])[0].Should().BeEmpty();
        TcgKeywordRuns.FindInLines(["First", "Strikes"])[1].Should().BeEmpty();
    }

    [Test]
    public void Split_keyword_match_is_case_sensitive()
    {
        var runs = TcgKeywordRuns.FindInLines(["first", "strike"]);

        runs[0].Should().BeEmpty();
        runs[1].Should().BeEmpty();
    }

    [Test]
    public void For_good_in_a_sentence_is_a_keyword()
        => TcgKeywordRuns.Find("Give a creature +1/+1 for good.").Should().Equal(new TcgKeywordRun(22, 8, "For good"));

    [Test]
    public void For_good_split_over_two_lines_reports_one_run_per_line()
    {
        var runs = TcgKeywordRuns.FindInLines(["Give a creature +1/+1 for", "good."]);

        runs[0].Should().Equal(new TcgKeywordRun(22, 3, "For good"));
        runs[1].Should().Equal(new TcgKeywordRun(0, 4, "For good"));
    }

    [Test]
    public void Recall_in_a_sentence_is_a_keyword()
        => TcgKeywordRuns.Find("On enter: recall your last fallen creature.").Should().Equal(new TcgKeywordRun(10, 6, "Recall"));

    [Test]
    public void Revive_in_a_sentence_is_a_keyword()
        => TcgKeywordRuns.Find("On enter: revive your last fallen creature.").Should().Equal(new TcgKeywordRun(10, 6, "Revive"));

    [Test]
    public void Buried_lowercase_words_are_not_keywords()
    {
        TcgKeywordRuns.Find("Move toward the guard.").Should().BeEmpty();
        TcgKeywordRuns.Find("It recalls the ward.").Should().BeEmpty();
    }

    [Test]
    public void Old_card_texts_keep_the_same_runs()
    {
        TcgKeywordRuns.Find("First Strike, Lifelink.").Should().Equal(new TcgKeywordRun(0, 12, "First Strike"), new TcgKeywordRun(14, 8, "Lifelink"));
        TcgKeywordRuns.Find("Guard. On enter: gain 2 life.").Should().Equal(new TcgKeywordRun(0, 5, "Guard"));
        TcgKeywordRuns.Find("Deal 3 damage to a creature.").Should().BeEmpty();
    }

    [Test]
    public void On_death_at_the_start_of_a_sentence_is_a_keyword()
        => TcgKeywordRuns.Find("On death: draw a card.").Should().Equal(new TcgKeywordRun(0, 8, "On death"));

    [Test]
    public void Lookalike_words_are_not_keywords()
    {
        TcgKeywordRuns.Find("It recalled the fallen creature.").Should().BeEmpty();
        TcgKeywordRuns.Find("It revived the fallen creature.").Should().BeEmpty();
        TcgKeywordRuns.Find("Give a creature +1/+1 for goods.").Should().BeEmpty();
        TcgKeywordRuns.Find("It triggers ondeath.").Should().BeEmpty();
    }

    [Test]
    public void Recall_revive_and_for_good_at_sentence_start_are_keywords()
    {
        TcgKeywordRuns.Find("Recall your last fallen creature.").Should().Equal(new TcgKeywordRun(0, 6, "Recall"));
        TcgKeywordRuns.Find("Revive your last fallen creature.").Should().Equal(new TcgKeywordRun(0, 6, "Revive"));
        TcgKeywordRuns.Find("For good, give a creature +1/+1.").Should().Equal(new TcgKeywordRun(0, 8, "For good"));
    }

    [Test]
    public void No_lines_means_no_runs()
        => TcgKeywordRuns.FindInLines(Array.Empty<string>()).Should().BeEmpty();
}
