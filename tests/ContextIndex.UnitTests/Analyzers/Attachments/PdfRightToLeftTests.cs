// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text;
using ContextIndex.Analyzers.Attachments;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Tests.Shared;

namespace ContextIndex.UnitTests.Analyzers.Attachments;

/// <summary>
/// Right-to-left text of PDF files. The stored lines are what PdfPig returns for invented sentences that Microsoft Edge printed to PDF: visual order,
/// Arabic in presentation forms (an editor shows them joined and reversed, as the PDF draws them). Every character is one glyph of the test file.
/// </summary>
public class PdfRightToLeftTests
{
    /// <summary>The previous in-process reader; <see cref="EnginePdfRightToLeftTests"/> runs the same cases with the engine's reader.</summary>
    protected virtual AttachmentAnalyzerBase Analyzer { get; } = new PdfAttachmentAnalyzer();

    /// <summary>The text of a one-page PDF with these glyph lines, without the page header.</summary>
    private async Task<string[]> ExtractAsync(IReadOnlyList<IReadOnlyList<string>> lines, bool rightToLeft = false, double markOffset = 0)
    {
        var bytes = AttachmentFixtures.GlyphPdf(lines, rightToLeft, markOffset);
        var context = new AnalysisContext
        {
            ProjectId = "p", SourceName = "docs", SourceKind = SourceKind.Documentation, DocumentKey = EntityKey.Document("docs", "a.pdf"),
            FactCertainty = Certainty.Documented,
        };
        var file = new BinarySourceFile
        {
            RelativePath = "a.pdf", Extension = ".pdf", SizeBytes = bytes.Length, SourceKind = SourceKind.Documentation,
            OpenAsync = _ => Task.FromResult<Stream>(new MemoryStream(bytes, writable: false)),
        };
        var result = await Analyzer.AnalyzeBinaryAsync(context, file, new BinaryAnalysisLimits(), TestContext.Current.CancellationToken);
        Assert.False(result.Skipped);
        return result.Text.Split('\n').Skip(1).Where(l => l.Length > 0).ToArray();
    }

    private static string[] Glyphs(string visual) => visual.Select(c => c.ToString()).ToArray();

    [Theory]
    // Arabic, alone and mixed with numbers and Latin words.
    [InlineData(".ﺔﯾﻣوﯾﻟا تﺎﺑﻠطﻟا لﺟﺳ مدﺎﺧﻟا ظﻔﺣﯾ", "يحفظ الخادم سجل الطلبات اليومية.")]
    [InlineData(".2026 مﺎﻋ ﻲﻓ رﯾدﻣﻟا ﻰﻟإ Billing API نﻣ 12 مﻗر رﯾرﻘﺗﻟا لﺻﯾ", "يصل التقرير رقم 12 من Billing API إلى المدير في عام 2026.")]
    [InlineData(".14-12 رطﺳﻟا ،3 ﺔﺣﻔﺻﻟا رظﻧا :«فﯾﺷرﻷا» ﺔﻣﺋﺎﻗ ﻲﻓ (Order) بﻠطﻟا", "الطلب (Order) في قائمة «الأرشيف»: انظر الصفحة 3، السطر 12-14.")]
    [InlineData(".{ب} و [أ] ﺎﺑﻠط ٣٥ ددﻋو ٢٠٢٦ مﺎﻋ", "عام ٢٠٢٦ وعدد ٣٥ طلبا [أ] و {ب}.")]
    [InlineData("مدﺧﺗﺳﻣﻟا لﯾﻟد :Release 4", "Release 4: دليل المستخدم")]
    [InlineData(".رﻻود 3.14 رﻌﺳﺑ Windows 11 ﺔﺧﺳﻧ ﻰﻠﻋ %20 مﺻﺧﻟا", "الخصم 20% على نسخة Windows 11 بسعر 3.14 دولار.")]
    // Hebrew (no presentation forms: the glyph positions show the visual order), with points.
    [InlineData(".2026 תנשמ (Orders) תונמזהה תמישר תא רמוש תרשה", "השרת שומר את רשימת ההזמנות (Orders) משנת 2026.")]
    [InlineData("םָלוֹע םוֹלָשׁ", "שָׁלוֹם עוֹלָם")]
    // Persian and Urdu keep their own letters (yeh, keheh, the Urdu heh).
    [InlineData(".دوﺷ ﯽﻣ هدﺎﺗﺳرﻓ رﯾدﻣ یارﺑ ﮫﺗﻔھ رھ شورﻓ شرازﮔ", "گزارش فروش هر هفته برای مدیر فرستاده می شود.")]
    [InlineData(".دﯾرﺧ ﯽﻣرﭼ تﮐاژ ﺞﻧﭘ ١۴٠٣ لﺎﺳ رد ﮏﭼوﮐ ی ﮫﻧﺎﺧﺑﺎﺗﮐ", "کتابخانه ی کوچک در سال ١۴٠٣ پنج ژاکت چرمی خرید.")]
    [InlineData("۔ﮯﮨ ﺎﺗرﮐ ظوﻔﺣﻣ تﺳرﮩﻓ ﯽﺋﻧ تار رﮨ مدﺎﺧ", "خادم ہر رات نئی فہرست محفوظ کرتا ہے۔")]
    [InlineData("۔ںﯾﮨ ﮏﯾﮭﭨ رﭨﮐاڈ ہﮐ ﺎھڑﭘ ﮯﻧ مﮨ", "ہم نے پڑھا کہ ڈاکٹر ٹھیک ہیں۔")]
    // Right-to-left words in left-to-right sentences.
    [InlineData("The Arabic word مدﺎﺧ means server (see page 3).", "The Arabic word خادم means server (see page 3).")]
    [InlineData("Options: ب ,أ and ج are listed.", "Options: أ, ب and ج are listed.")]
    public async Task A_line_in_visual_order_is_read_in_logical_order(string visual, string logical) =>
        Assert.Equal([logical.Normalize(NormalizationForm.FormC)], (await ExtractAsync([Glyphs(visual)])).Select(l => l.Normalize(NormalizationForm.FormC)));

    [Fact]
    public async Task A_line_of_mostly_Latin_words_takes_the_direction_of_its_page()
    {
        var lines = await ExtractAsync([Glyphs(".ﺔﯾﻣوﯾﻟا تﺎﺑﻠطﻟا لﺟﺳ مدﺎﺧﻟا ظﻔﺣﯾ"), Glyphs("Microsoft Visual Studio Code مدﺧﺗﺳا")]);

        Assert.Equal(["يحفظ الخادم سجل الطلبات اليومية.", "استخدم Microsoft Visual Studio Code"], lines);
    }

    [Fact]
    public async Task A_ligature_glyph_keeps_the_order_of_its_letters()
    {
        // Traditional Arabic draws lam, meem and jeem as one glyph.
        const string visual = ".مﻼﻋﻺﻟ ﱃوﻷا ﺔﻋﻮﻤلمجا ﰲ ﺪﻳﺪﳉا ﺪﻠلمجا ﻊﻤﻠﻳ";
        var parts = visual.Split("لمج");
        string[] line = [.. parts.SelectMany((part, i) => i == 0 ? Glyphs(part) : ["لمج", .. Glyphs(part)])];
        Assert.Equal(3, parts.Length);

        var text = Assert.Single(await ExtractAsync([line]));

        Assert.Equal("يلمع المجلد الجديد في المجموعة الأولى للإعلام.", text);
    }

    [Fact]
    public async Task A_space_before_an_offset_vowel_mark_is_not_part_of_the_word()
    {
        var text = Assert.Single(await ExtractAsync([Glyphs(".ِﺪﯿِﻛْﺄﱠﺘﻟا َﻞِﺋﺎَﺳَر ُﺐَﺘْﻜَﻤﻟا ُﻞِﺳْﺮُﻳ")], markOffset: 3));

        // Canonical order: a font's shadda with fatha is one glyph, whose two marks come in the other order.
        Assert.Equal("يُرْسِلُ المَكْتَبُ رَسَائِلَ التَّأْكِيدِ.".Normalize(NormalizationForm.FormC), text.Normalize(NormalizationForm.FormC));
    }

    [Fact]
    public async Task Right_to_left_text_stored_in_logical_order_is_not_reversed()
    {
        // Placed from right to left: the first letter of the content stream is the rightmost one.
        var lines = await ExtractAsync([Glyphs("يحفظ الخادم السجل.")], rightToLeft: true);

        Assert.Equal(["يحفظ الخادم السجل."], lines);
    }

    [Fact]
    public async Task Left_to_right_lines_of_a_mixed_page_stay_as_they_are()
    {
        var lines = await ExtractAsync([Glyphs("x = 5 + 3 (12) [ok]."), Glyphs(".ﺔﯾﻣوﯾﻟا تﺎﺑﻠطﻟا لﺟﺳ مدﺎﺧﻟا ظﻔﺣﯾ")]);

        Assert.Equal(["x = 5 + 3 (12) [ok].", "يحفظ الخادم سجل الطلبات اليومية."], lines);
    }
}
