using Chaos.Client.Systems;
using Chaos.Client.ViewModel;
using Chaos.DarkAges.Definitions;

namespace Chaos.Client.Tests;

public sealed class SpellBookChantsTests
{
    //the chants are read again just after the login, when the server has already sent each spell's target filter
    [Test]
    public async Task New_chants_keep_the_spells_target_filter()
    {
        var book = new SpellBook();
        book.SetSlot(2, 7, "ard ioc (Lev:10/50)", SpellType.Targeted, "Who?", 3);
        book.SetTargetFilter(2, SpellTargetFilter.AliveOnly);
        byte changed = 0;
        book.SlotChanged += slot => changed = slot;

        book.SetChants(2, ["Heal"]);

        var spell = book.GetSlot(2);
        await Assert.That(book.GetTargetFilter(2)).IsEqualTo(SpellTargetFilter.AliveOnly);
        await Assert.That(TabTargeting.IsOffensive(book.GetTargetFilter(2))).IsFalse();
        await Assert.That(spell.Chants![0]).IsEqualTo("Heal");
        await Assert.That(spell.Name).IsEqualTo("ard ioc (Lev:10/50)");
        await Assert.That(spell.Prompt).IsEqualTo("Who?");
        await Assert.That(spell.CastLines).IsEqualTo((byte)3);
        await Assert.That(changed).IsEqualTo((byte)2);
    }

    [Test]
    public async Task Another_spell_in_the_slot_still_forgets_the_filter()
    {
        var book = new SpellBook();
        book.SetSlot(2, 7, "ard ioc", SpellType.Targeted);
        book.SetTargetFilter(2, SpellTargetFilter.AliveOnly);

        book.SetSlot(2, 8, "zap", SpellType.Targeted);

        await Assert.That(book.GetTargetFilter(2)).IsEqualTo(SpellTargetFilter.None);
    }
}
