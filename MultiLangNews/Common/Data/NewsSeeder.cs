using MultiLangNews.Common.Models;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace MultiLangNews.Common.Data;

public static class NewsSeeder
{
    public static async Task SeedAsync(INewsRepository repo)
    {
        var existing = await repo.GetLatestAsync(limit: 1);
        if (existing.Count > 0)
        {
            return; // Already seeded
        }

        var now = DateTimeOffset.UtcNow;

        var samples = new List<NewsArticle>
        {
            new()
            {
                Id = "seed-tech-01",
                Category = "technology",
                SourceUrlHash = "seed-hash-tech-01",
                SourceName = "Global Tech Wire",
                PublishedAt = now.AddMinutes(-25),
                ImageUrl = "https://images.unsplash.com/photo-1677442136019-21780ecad995?auto=format&fit=crop&w=1200&q=80",
                Editions = new Dictionary<string, LocalizedEdition>
                {
                    ["en"] = new(
                        Title: "European AI Safety Accord Sets New Transparency Rules for Frontier Models",
                        Summary: "Regulators and major research labs have agreed on standardized safety evaluations and watermark disclosures for high-capability AI systems.",
                        BodyMarkdown: """
                            European technology ministers and leading artificial intelligence laboratories signed a joint transparency framework on Saturday aimed at standardizing safety testing for next-generation models.

                            ## Key Requirements
                            * **Pre-deployment audits:** Independent red-team evaluations before public release.
                            * **Synthetic media labels:** Cryptographic provenance tags on AI-generated audio and video.
                            * **Energy reporting:** Mandatory disclosure of training compute and data-center power usage.

                            Industry analysts say the accord bridges regulatory gaps while giving smaller European startups predictable compliance rules.
                            """,
                        Slug: "european-ai-safety-accord-transparency-rules"
                    ),
                    ["sv"] = new(
                        Title: "Europeiskt AI-avtal inför nya insynsregler för avancerade språkmodeller",
                        Summary: "Tillsynsmyndigheter och forskningslabb har enats om gemensamma säkerhetstester och krav på märkning av AI-genererat material.",
                        BodyMarkdown: """
                            Europeiska teknikministrar och ledande AI-laboratorier undertecknade på lördagen ett nytt ramverk för ökad transparens och säkerhetstestning av nästa generations modeller.

                            ## Viktigaste kraven
                            * **Oberoende granskning:** Säkerhetstester ska genomföras före lansering.
                            * **Märkning av syntetiskt innehåll:** Krypto-signaturer på AI-genererad bild och ljud.
                            * **Energi-rapportering:** Krav på redovisning av elförbrukning i datacenter.

                            Analytiker bedömer att överenskommelsen skapar tydligare spelregler för både stora aktörer och europeiska uppstartsbolag.
                            """,
                        Slug: "europeiskt-ai-avtal-nya-insynsregler"
                    ),
                    ["fa"] = new(
                        Title: "توافق‌نامه ایمنی هوش مصنوعی اروپا قوانین شفافیت جدیدی برای مدل‌های پیشرفته تعیین کرد",
                        Summary: "نهادهای نظارتی و آزمایشگاه‌های بزرگ تحقیقاتی بر سر ارزیابی‌های استاندارد ایمنی و برچسب‌گذاری محتوای تولیدشده با هوش مصنوعی به توافق رسیدند.",
                        BodyMarkdown: """
                            وزیران فناوری اروپا و آزمایشگاه‌های پیشرو در حوزه هوش مصنوعی روز شنبه چارچوب مشترک شفافیت را امضا کردند که هدف آن استانداردسازی آزمایش‌های ایمنی برای مدل‌های نسل جدید است.

                            ## الزامات کلیدی این توافق
                            * **ممیزی پیش از انتشار:** انجام ارزیابی‌های مستقل امنیتی پیش از عرضه عمومی مدل‌ها.
                            * **برچسب‌گذاری رسانه‌های مصنوعی:** افزودن نشانگرهای دیجیتال به صدا و تصویر تولیدشده با هوش مصنوعی.
                            * **گزارش مصرف انرژی:** شفاف‌سازی میزان توان محاسباتی و مصرف برق مراکز داده.

                            تحلیلگران صنعت فناوری معتقدند این توافق ضمن پر کردن خلأهای قانونی، مسیر روشن‌تری پیش روی استارتاپ‌های اروپایی قرار می‌دهد.
                            """,
                        Slug: "توافق-نامه-ایمنی-هوش-مصنوعی-اروپا"
                    )
                }
            },
            new()
            {
                Id = "seed-local-01",
                Category = "local",
                SourceUrlHash = "seed-hash-local-01",
                SourceName = "Stockholm & Tyresö Desk",
                PublishedAt = now.AddHours(-1),
                ImageUrl = "https://images.unsplash.com/photo-1509356843151-3e7d96241e11?auto=format&fit=crop&w=1200&q=80",
                Editions = new Dictionary<string, LocalizedEdition>
                {
                    ["en"] = new(
                        Title: "Stockholm Archipelago Ferry Routes Expand Winter Electric Fleet",
                        Summary: "Two new high-speed battery-electric vessels will enter service this month, cutting emissions and winter travel times for coastal commuters.",
                        BodyMarkdown: """
                            Regional transit officials confirmed that two new battery-electric commuter ferries will begin operating between central Stockholm and the southern archipelago later this month.

                            Equipped with rapid-charging docks, the vessels reduce crossing times by 15 minutes while eliminating diesel exhaust in sensitive coastal waters.
                            """,
                        Slug: "stockholm-archipelago-winter-electric-ferries"
                    ),
                    ["sv"] = new(
                        Title: "Skärgårdstrafiken i Stockholm utökar med nya eldrivna pendelbåtar i vinter",
                        Summary: "Två nya snabbgående elbåtar tas i drift under månaden och kortar restiden för pendlare mellan innerstaden och södra skärgården.",
                        BodyMarkdown: """
                            Regionens trafikförvaltning bekräftar att två nya batteridrivna pendelbåtar börjar trafikera sträckan mellan centrala Stockholm och södra skärgården senare i månaden.

                            Tack vare snabbladdning vid kaj minskar restiden med omkring 15 minuter samtidigt som utsläppen i skärgårdsmiljön sjunker kraftigt.
                            """,
                        Slug: "skargardstrafiken-stockholm-nya-eldrivna-pendelbatar"
                    ),
                    ["fa"] = new(
                        Title: "ناوگان کشتی‌های برقی مجمع‌الجزایر استکهلم در زمستان گسترش می‌یابد",
                        Summary: "دو شناور سریع‌السیر تمام‌برقی جدید این ماه وارد مدار خدمت می‌شوند و زمان سفر زمستانی مسافران ساحلی را کاهش می‌دهند.",
                        BodyMarkdown: """
                            مقامات حمل‌ونقل منطقه‌ای تأیید کردند که دو کشتی مسافربری تمام‌برقی جدید از اواخر این ماه فعالیت خود را میان مرکز استکهلم و بخش جنوبی مجمع‌الجزایر آغاز خواهند کرد.

                            این شناورها با بهره‌گیری از ایستگاه‌های شارژ سریع، زمان عبور را ۱۵ دقیقه کاهش داده و آلودگی صوتی و زیست‌محیطی را به حداقل می‌رسانند.
                            """,
                        Slug: "ناوگان-کشتی-های-برقی-استکهلم"
                    )
                }
            },
            new()
            {
                Id = "seed-science-01",
                Category = "science",
                SourceUrlHash = "seed-hash-science-01",
                SourceName = "Nordic Science Review",
                PublishedAt = now.AddHours(-2),
                ImageUrl = "https://images.unsplash.com/photo-1518837695005-2083093ee35b?auto=format&fit=crop&w=1200&q=80",
                Editions = new Dictionary<string, LocalizedEdition>
                {
                    ["en"] = new(
                        Title: "Deep-Ocean Sensor Network Maps Rapid Heat Shifts in the North Atlantic",
                        Summary: "Autonomous floats deployed across 3,000 meters of ocean depth reveal sharper seasonal temperature swings than climate models predicted.",
                        BodyMarkdown: """
                            An international oceanography consortium has published two years of continuous data from 400 autonomous deep-sea floats across the North Atlantic.

                            The findings provide coastal meteorologists with higher-precision forecasts for European winter storm tracks.
                            """,
                        Slug: "deep-ocean-sensor-network-north-atlantic"
                    ),
                    ["sv"] = new(
                        Title: "Djuphavssensorer kartlägger snabba temperaturförändringar i Nordatlanten",
                        Summary: "Autonoma mätbojar på 3 000 meters djup visar tydligare säsongsväxlingar än tidigare klimatmodeller beräknat.",
                        BodyMarkdown: """
                            Ett internationellt forskarlag har publicerat två års mätdata från 400 autonoma djuphavsbojar i Nordatlanten.

                            Resultaten ger meteorologer betydligt bättre underlag för att förutse vinterstormar över norra Europa.
                            """,
                        Slug: "djuphavssensorer-temperaturforandringar-nordatlanten"
                    ),
                    ["fa"] = new(
                        Title: "شبکه حسگرهای اعماق اقیانوس تغییرات سریع دما در اقیانوس اطلس شمالی را ثبت کرد",
                        Summary: "شناورهای خودکار در عمق ۳۰۰۰ متری اقیانوس نوسانات فصلی شدیدتری نسبت به پیش‌بینی مدل‌های اقلیمی نشان می‌دهند.",
                        BodyMarkdown: """
                            یک کنسرسیوم بین‌المللی اقیانوس‌شناسی داده‌های دو سال پایش مداوم از ۴۰۰ شناور خودکار در اعماق اقیانوس اطلس شمالی را منتشر کرد.

                            این یافته‌ها به هواشناسان کمک می‌کند مسیر طوفان‌های زمستانی اروپا را با دقت بسیار بالاتری پیش‌بینی کنند.
                            """,
                        Slug: "شبکه-حسگرهای-اعماق-اقیانوس-اطلس"
                    )
                }
            },
            new()
            {
                Id = "seed-world-01",
                Category = "world",
                SourceUrlHash = "seed-hash-world-01",
                SourceName = "World Desk",
                PublishedAt = now.AddHours(-3),
                ImageUrl = "https://images.unsplash.com/photo-1509391366360-2e959784a276?auto=format&fit=crop&w=1200&q=80",
                Editions = new Dictionary<string, LocalizedEdition>
                {
                    ["en"] = new(
                        Title: "Global Clean-Grid Investment Surpasses Fossil Power Spending for Third Year",
                        Summary: "New energy agency figures highlight record battery storage installations across Asia and Europe.",
                        BodyMarkdown: "Global investment in renewable power grids and utility-scale batteries reached a new annual milestone according to international energy analysts.",
                        Slug: "global-clean-grid-investment-milestone"
                    ),
                    ["sv"] = new(
                        Title: "Globala investeringar i gröna elnät överträffar fossila kraftslag tredje året i rad",
                        Summary: "Ny statistik visar rekordstor utbyggnad av batterilager i både Europa och Asien.",
                        BodyMarkdown: "De globala investeringarna i förnybara elnät och storskalig batterilagring nådde en ny rekordnivå enligt färska branschsiffror.",
                        Slug: "globala-investeringar-grona-elnat-rekord"
                    ),
                    ["fa"] = new(
                        Title: "سرمایه‌گذاری جهانی در شبکه‌های برق پاک برای سومین سال از سوخت‌های فسیلی پیشی گرفت",
                        Summary: "آمارهای جدید انرژی از رکوردشکنی نصب باتری‌های ذخیره انرژی در آسیا و اروپا حکایت دارد.",
                        BodyMarkdown: "بر اساس گزارش تحلیلگران بین‌المللی انرژی، سرمایه‌گذاری جهانی در شبکه‌های برق تجدیدپذیر و باتری‌های مقیاس بزرگ به رکورد تازه‌ای دست یافته است.",
                        Slug: "سرمایه-گذاری-جهانی-شبکه-برق-پاک"
                    )
                }
            },
            new()
            {
                Id = "seed-politics-01",
                Category = "politics",
                SourceUrlHash = "seed-hash-politics-01",
                SourceName = "Parliament Bureau",
                PublishedAt = now.AddHours(-4),
                ImageUrl = null, // Intentionally null to test text-only headline rail
                Editions = new Dictionary<string, LocalizedEdition>
                {
                    ["en"] = new(
                        Title: "Nordic Finance Ministers Meet to Coordinate Cross-Border Digital ID Standards",
                        Summary: "The talks aim to let citizens access banking and healthcare services seamlessly across Sweden, Norway, Finland, and Denmark.",
                        BodyMarkdown: "Finance and digitalization ministers met this week to finalize technical interoperability for electronic identification across Nordic borders.",
                        Slug: "nordic-ministers-cross-border-digital-id"
                    ),
                    ["sv"] = new(
                        Title: "Nordiska ministrar möts om gemensam gränsöverskridande e-legitimation",
                        Summary: "Målet är att medborgare enkelt ska kunna använda bank- och vårdtjänster mellan Sverige, Norge, Finland och Danmark.",
                        BodyMarkdown: "Finans- och digitaliseringsministrar samlades i veckan för att slutföra tekniska standarder för e-legitimation över de nordiska gränserna.",
                        Slug: "nordiska-ministrar-gemensam-e-legitimation"
                    ),
                    ["fa"] = new(
                        Title: "نشست وزیران کشورهای نوردیک برای هماهنگی استانداردهای هویت دیجیتال فرامرزی",
                        Summary: "هدف این مذاکرات دسترسی آسان شهروندان به خدمات بانکی و درمانی میان سوئد، نروژ، فنلاند و دانمارک است.",
                        BodyMarkdown: "وزیران دارایی و دیجیتال‌سازی این هفته برای نهایی کردن استانداردهای فنی شناسایی الکترونیکی در مرزهای کشورهای نوردیک گرد هم آمدند.",
                        Slug: "نشست-وزیران-نوردیک-هویت-دیجیتال"
                    )
                }
            },
            new()
            {
                Id = "seed-health-01",
                Category = "health",
                SourceUrlHash = "seed-hash-health-01",
                SourceName = "Health & Medicine",
                PublishedAt = now.AddHours(-5),
                ImageUrl = "https://images.unsplash.com/photo-1576091160399-112ba8d25d1d?auto=format&fit=crop&w=1200&q=80",
                Editions = new Dictionary<string, LocalizedEdition>
                {
                    ["en"] = new(
                        Title: "Clinical Trial Shows Daylight-Simulating Lighting Improves Winter Sleep Quality",
                        Summary: "Researchers tracked 600 northern-latitude office workers over four months to measure circadian rhythm recovery.",
                        BodyMarkdown: "A randomized controlled study conducted across Nordic workplaces found that dynamic morning spectrum lighting significantly improved sleep efficiency during dark winter months.",
                        Slug: "daylight-simulating-lighting-winter-sleep"
                    ),
                    ["sv"] = new(
                        Title: "Ny studie: Dagsljusliknande kontorsbelysning förbättrar sömnen under vintern",
                        Summary: "Forskare följde 600 kontorsarbetare under fyra vintermånader för att mäta dygnsrytm och trötthet.",
                        BodyMarkdown: "En kontrollerad studie vid nordiska arbetsplatser visar att dynamiskt morgonljus märkbart förbättrar sömnkvaliteten under det mörka vinterhalvåret.",
                        Slug: "dagsljusliknande-belysning-forbattrar-somnen"
                    ),
                    ["fa"] = new(
                        Title: "کارآزمایی بالینی نشان داد نورپردازی شبیه‌ساز نور روز کیفیت خواب زمستانی را بهبود می‌بخشد",
                        Summary: "پژوهشگران وضعیت ۶۰۰ کارمند در عرض‌های جغرافیایی شمالی را طی چهار ماه برای سنجش ریتم شبانه‌روزی بررسی کردند.",
                        BodyMarkdown: "یک مطالعه کنترل‌شده در محیط‌های کاری شمال اروپا نشان داد که نورپردازی پویا در ساعات صبح کیفیت خواب را در ماه‌های تاریک زمستان به شکل چشمگیری افزایش می‌دهد.",
                        Slug: "نورپردازی-شبیه-ساز-نور-روز-کیفیت-خواب"
                    )
                }
            }
        };

        foreach (var article in samples)
        {
            await repo.UpsertArticleAsync(article);
        }
    }
}
