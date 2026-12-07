using System.Globalization;

namespace Jega.Core.Tests;

// The log's lines: logfmt, one per event, quoted where a value has a space, never the key or the token.
public class LogTests
{
    private static readonly DateTime At = new(2026, 11, 7, 9, 30, 5, 123, DateTimeKind.Utc);

    [Fact]
    public void A_line_is_time_level_msg_and_the_fields_in_order()
    {
        var line = Log.Line(At, "info", "http", [("method", "GET"), ("status", 200), ("ms", 12L), ("retried", true), ("share", 2.5)]);
        Assert.Equal("time=2026-11-07T09:30:05.123Z level=info msg=http method=GET status=200 ms=12 retried=true share=2.5", line);
    }

    // A position a hair west of 0 is 0 in a report, not "-0" (which reads as a sign that means something).
    [Theory]
    [InlineData(-0.0001, "0.###", "0")]
    [InlineData(-0.4, "0", "0")]
    [InlineData(-0.04, "0.0", "0.0")]
    [InlineData(-0.0, null, "0")]
    [InlineData(-12.6849, "0.###", "-12.685")]
    [InlineData(-0.6, "0", "-1")]
    public void A_number_that_rounds_to_0_is_written_without_a_minus(double value, string? format, string written) =>
        Assert.Equal(written, Log.Number(value, format));

    [Fact]
    public void A_field_of_minus_0_is_0() =>
        Assert.EndsWith(" x=0 y=0", Log.Line(At, "info", "m", [("x", -0.0), ("y", -0.0f)]));

    [Fact]
    public void A_value_with_a_space_a_quote_or_a_line_break_is_quoted_and_escaped_and_one_without_a_value_left_out()
    {
        var line = Log.Line(At, "warn", "part missing",
            [("why", "Datafordeleren svarede \"500\"\nprøv igen"), ("path", @"C:\Jega"), ("none", null), ("empty", ""), ("eq", "a=b"), ("part", "lots")]);
        Assert.Equal("time=2026-11-07T09:30:05.123Z level=warn msg=\"part missing\" why=\"Datafordeleren svarede \\\"500\\\"\\nprøv igen\" "
            + "path=\"C:\\\\Jega\" empty=\"\" eq=\"a=b\" part=lots", line);
    }

    [Fact]
    public void The_key_and_the_token_are_blanked_in_urls_messages_and_fields()
    {
        var line = Log.Line(At, "error", "failed at https://x.dk/?apiKey=secret-key&a=1",
            [("url", "https://wfs.datafordeler.dk/x?service=WFS&apiKey=secret-key&token=secret-token"), ("key", "secret-key"), ("Token", "secret-token")]);
        Assert.DoesNotContain("secret", line);
        Assert.Equal("time=2026-11-07T09:30:05.123Z level=error msg=\"failed at https://x.dk/?apiKey=***&a=1\" "
            + "url=\"https://wfs.datafordeler.dk/x?service=WFS&apiKey=***&token=***\" key=*** Token=***", line);
    }

    [Fact]
    public void The_address_field_s_text_is_blanked_in_urls_and_fields_but_not_other_words_ending_in_tekst()
    {
        var line = Log.Line(At, "info", "http",
            [("url", "https://api.dataforsyningen.dk/adressevaelger/sog?tekst=R%C3%A5dhuspl&maksimum=8&token=secret-token"),
                ("tekst", "Rådhuspl"), ("field", "husnummertekst=Rådhuspladsen 1")]);
        Assert.DoesNotContain("R%C3%A5dhuspl", line);
        Assert.Equal("time=2026-11-07T09:30:05.123Z level=info msg=http "
            + "url=\"https://api.dataforsyningen.dk/adressevaelger/sog?tekst=***&maksimum=8&token=***\" tekst=*** "
            + "field=\"husnummertekst=Rådhuspladsen 1\"", line);
    }

    [Fact]
    public void The_text_is_blanked_also_in_the_middle_of_a_url_and_in_capitals()
    {
        var line = Log.Line(At, "info", "http",
            [("url", "https://x.dk/sog?maksimum=8&tekst=Skolegade&type=adresse"), ("also", "https://x.dk/sog?TEKST=Skolegade")]);
        Assert.DoesNotContain("Skolegade", line);
        Assert.EndsWith("url=\"https://x.dk/sog?maksimum=8&tekst=***&type=adresse\" also=\"https://x.dk/sog?TEKST=***\"", line);
    }

    // Two commands at once (a fetch going on as another starts): each line carries its own op, never the other's.
    [Fact]
    public async Task Two_ops_at_once_keep_their_own_ids()
    {
        var heard = new System.Collections.Concurrent.ConcurrentQueue<string>();
        using (Log.Capture(heard.Enqueue))
        {
            async Task Run(string name)
            {
                using (Log.Op(name))
                {
                    for (var i = 0; i < 5; i++)
                    {
                        await Task.Yield();
                        Log.Info("work", ("of", name));
                    }
                }
            }
            await Task.WhenAll(Task.Run(() => Run("first")), Task.Run(() => Run("second")));
        }
        Assert.Equal(10, heard.Count);
        foreach (var name in new[] { "first", "second" })
        {
            var ops = heard.Where(l => l.Contains($"of={name}", StringComparison.Ordinal)).Select(OpOf).Distinct().ToList();
            Assert.EndsWith($"/{name}", Assert.Single(ops));
        }
    }

    [Fact]
    public async Task A_capture_hears_this_flow_s_lines_also_from_its_tasks()
    {
        var heard = new List<string>();
        using (Log.Capture(heard.Add))
        {
            Log.Warn("part missing", ("part", "roads"));
            await Task.Run(() => Log.Error("stopped"));
        }
        Log.Info("not heard");
        Assert.Equal(2, heard.Count);
        Assert.Matches(@"^time=\S+Z level=warn msg=""part missing"" part=roads$", heard[0]);
        Assert.Matches(@"^time=\S+Z level=error msg=stopped$", heard[1]);
    }

    [Fact]
    public async Task An_op_s_lines_all_carry_its_id_also_from_its_parallel_tasks_and_awaits()
    {
        var heard = new System.Collections.Concurrent.ConcurrentQueue<string>();
        using (Log.Capture(heard.Enqueue))
        {
            using (Log.Op("address"))
            {
                Log.Info("start");
                await Task.Run(() => Log.Info("task"));
                Parallel.For(0, 4, i => Log.Info("part", ("i", i)));
                await Task.Yield();
                await Task.WhenAll(Task.Run(() => Log.Warn("a")), Task.Run(() => Log.Warn("b")));
            }
            Log.Info("after");
        }
        var lines = heard.ToList();
        Assert.Equal(9, lines.Count);
        var op = Assert.Single(lines.Take(8).Select(OpOf).Distinct());
        Assert.Matches(@"^[0-9a-f]{6}/address$", op);
        Assert.Matches(@"^time=\S+Z level=info msg=start op=[0-9a-f]{6}/address$", lines[0]);
        Assert.Matches(@"^time=\S+Z level=info msg=after$", lines[8]);
    }

    [Fact]
    public void Without_an_op_a_line_has_no_op_field_and_two_ops_have_their_own_ids()
    {
        var heard = Heard(() =>
        {
            Log.Info("before");
            using (Log.Op("refresh"))
            {
                Log.Info("one");
            }
            using (Log.Op("refresh"))
            {
                Log.Info("two");
            }
        });
        Assert.DoesNotContain(" op=", heard[0]);
        Assert.NotEqual(OpOf(heard[1]), OpOf(heard[2]));
    }

    [Fact]
    public void An_op_inside_an_op_keeps_the_outer_id_until_the_outer_ends()
    {
        var heard = Heard(() =>
        {
            using (Log.Op("context"))
            {
                using (Log.Op("refresh"))
                {
                    Log.Info("inner");
                }
                Log.Info("outer");
            }
            Log.Info("none");
        });
        Assert.EndsWith("/context", OpOf(heard[0]));
        Assert.Equal(OpOf(heard[0]), OpOf(heard[1]));
        Assert.DoesNotContain(" op=", heard[2]);
    }

    [Fact]
    public async Task Once_is_true_the_first_time_a_key_is_asked_in_an_op_and_again_in_the_next_op()
    {
        using (Log.Op("settings"))
        {
            Assert.True(Log.Once("part surroundings"));
            Assert.False(Log.Once("part surroundings"));
            Assert.True(Log.Once("part facts"));
            // An op inside it is the same command.
            using (Log.Op("refresh"))
            {
                Assert.False(Log.Once("part surroundings"));
            }
            // Its tasks are in it too.
            Assert.False(await Task.Run(() => Log.Once("part facts")));
        }
        using (Log.Op("settings"))
        {
            Assert.True(Log.Once("part surroundings"));
        }
    }

    [Fact]
    public void Outside_an_op_Once_is_true_the_first_time_a_key_is_asked_in_the_session()
    {
        // The terrain lines' updater runs in no op, at every edit.
        var key = "terrain " + Guid.NewGuid();
        Assert.True(Log.Once(key));
        Assert.False(Log.Once(key));
        using (Log.Op("refresh"))
        {
            Assert.True(Log.Once(key));
        }
    }

    [Fact]
    public void A_step_is_one_line_as_it_ends_with_its_time_its_op_and_the_sizes_given_and_added()
    {
        var heard = Heard(() =>
        {
            using (Log.Op("terrain"))
            {
                var points = Log.Step("compute", step =>
                {
                    Log.Info("inside");
                    step.Add("points", 1200);
                    return 1200;
                }, ("what", "toposolid"));
                Assert.Equal(1200, points);
            }
        });
        Assert.Equal(2, heard.Count);
        Assert.Matches(@"^time=\S+Z level=info msg=inside op=[0-9a-f]{6}/terrain$", heard[0]);
        Assert.Matches(@"^time=\S+Z level=info msg=step op=[0-9a-f]{6}/terrain step=compute ms=\d+ what=toposolid points=1200$", heard[1]);
    }

    [Fact]
    public async Task An_async_step_is_timed_until_its_task_ends_and_its_sizes_can_come_from_parallel_work()
    {
        var heard = new System.Collections.Concurrent.ConcurrentQueue<string>();
        using (Log.Capture(heard.Enqueue))
        {
            await Log.StepAsync("draw", async step =>
            {
                await Task.Delay(30);
                Parallel.For(0, 3, i => step.Add("part" + i, i));
            });
        }
        var line = Assert.Single(heard);
        Assert.Matches(@"^time=\S+Z level=info msg=step step=draw ms=(\d+) part\d=\d part\d=\d part\d=\d$", line);
        Assert.True(long.Parse(System.Text.RegularExpressions.Regex.Match(line, @"ms=(\d+)").Groups[1].Value) >= 25);
    }

    [Fact]
    public async Task A_step_that_throws_says_so_on_its_line_and_the_exception_goes_on_unchanged()
    {
        var heard = new List<string>();
        var thrown = new InvalidOperationException("no points");
        using (Log.Capture(heard.Add))
        {
            var caught = Assert.Throws<InvalidOperationException>(() => Log.Step("compute", step =>
            {
                step.Add("points", 0);
                throw thrown;
            }));
            Assert.Same(thrown, caught);
            Assert.Contains(nameof(A_step_that_throws_says_so_on_its_line_and_the_exception_goes_on_unchanged), caught.StackTrace);
            await Assert.ThrowsAsync<OperationCanceledException>(() => Log.StepAsync("fetch", async _ =>
            {
                await Task.Yield();
                throw new OperationCanceledException();
            }));
        }
        Assert.Equal(2, heard.Count);
        Assert.Matches(@"^time=\S+Z level=warn msg=step step=compute ms=\d+ points=0 failed=true type=InvalidOperationException why=""no points""$", heard[0]);
        Assert.Matches(@"^time=\S+Z level=info msg=step step=fetch ms=\d+ cancelled=true$", heard[1]);
    }

    [Fact]
    public void A_note_of_several_lines_with_a_key_in_a_url_is_one_line_blanked()
    {
        var heard = Heard(() => Log.Info("Refresh in \"Site\"\n  before: https://x.dk/wfs?apiKey=secret-key\n  after: none"));
        Assert.Matches(@"^time=\S+Z level=info msg=""Refresh in \\""Site\\""\\n  before: https://x.dk/wfs\?apiKey=\*\*\*\\n  after: none""$", Assert.Single(heard));
    }

    [Fact]
    public void A_fault_is_one_line_with_its_type_reason_and_stack_trace()
    {
        var heard = Heard(() => Log.Fault("test", Thrown(() => throw new InvalidOperationException("broke", new KeyNotFoundException("inside")))));
        var line = Assert.Single(heard);
        Assert.DoesNotContain('\n', line);
        Assert.Matches(@"^time=\S+Z level=error msg=fault where=test type=System.InvalidOperationException why=broke stack=""\s*at .*Thrown.*"" inner=""System.Collections.Generic.KeyNotFoundException: inside""$", line);
    }

    [Fact]
    public void A_fault_is_blanked_like_any_other_line()
    {
        var heard = Heard(() => Log.Fault("test", Thrown(() => throw new InvalidOperationException("at https://x.dk/?apiKey=secret-key&token=secret-token\""))));
        Assert.DoesNotContain("secret", Assert.Single(heard));
        Assert.Contains("why=\"at https://x.dk/?apiKey=***&token=***\\\"\"", heard[0]);
    }

    [Fact]
    public void Caught_says_a_service_s_failure_and_a_bad_file_in_one_line_and_anything_else_as_a_fault()
    {
        var heard = Heard(() =>
        {
            Log.Caught("Load", new FetchException("Datafordeleren: HTTP 500.", 500, what: "Datafordeleren"));
            Log.Caught("Load", new TerrainGridException("no points"));
            Log.Caught("Load", Thrown(() => throw new NullReferenceException()));
        });
        Assert.Equal(3, heard.Count);
        Assert.Matches(@"^time=\S+Z level=error msg=failed where=Load why=""Datafordeleren: HTTP 500."" what=Datafordeleren status=500 noAnswer=false$", heard[0]);
        Assert.Matches(@"^time=\S+Z level=error msg=failed where=Load why=""no points""$", heard[1]);
        Assert.Matches(@"^time=\S+Z level=error msg=fault where=Load type=System.NullReferenceException .* stack=", heard[2]);
    }

    // A FormatException from Jega's own code (a text's {1} with one value) is Jega's fault, with its stack; only what
    // the model keeps, damaged, is one line, as a bad file.
    [Fact]
    public void A_format_failure_in_Jegas_own_code_is_a_fault_and_damaged_kept_data_one_line()
    {
        var heard = Heard(() =>
        {
            Log.Caught("Export", Thrown(() => _ = string.Format(System.Globalization.CultureInfo.InvariantCulture, "{1}", "one")));
            Log.Caught("Export", Thrown(() => throw new StoredDataException("bad bytes")));
        });
        Assert.Equal(2, heard.Count);
        Assert.Matches(@"^time=\S+Z level=error msg=fault where=Export type=System.FormatException .* stack=", heard[0]);
        Assert.Matches(@"^time=\S+Z level=error msg=failed where=Export why=""bad bytes""$", heard[1]);
    }

    [Fact]
    public void A_failure_said_once_as_a_key_is_caught_once_per_op_and_not_after_Once_said_it()
    {
        var heard = Heard(() =>
        {
            using (Log.Op("settings"))
            {
                // The site plan drawn again at open and at OK: the same unreadable part, one line.
                Log.Caught("Settings", Log.SaidOnceAs(new StoredDataException("bad bytes"), "part surroundings bad bytes"));
                Log.Caught("Settings", Log.SaidOnceAs(new StoredDataException("bad bytes"), "part surroundings bad bytes"));
            }
            using (Log.Op("refresh"))
            {
                // A reader that went on without it said it first.
                Assert.True(Log.Once("part surroundings bad bytes"));
                Log.Caught("Refresh", Log.SaidOnceAs(new StoredDataException("bad bytes"), "part surroundings bad bytes"));
                // Anything else is said every time.
                Log.Caught("Refresh", new StoredDataException("bad bytes"));
            }
        });
        Assert.Equal(2, heard.Count);
        Assert.Contains("where=Settings", heard[0]);
        Assert.Contains("where=Refresh", heard[1]);
    }

    // At the outermost net a known failure got past every catch meant for it: only the stack says which call threw.
    [Fact]
    public void What_escapes_to_an_outermost_net_is_a_fault_with_its_stack_even_a_known_failure()
    {
        var heard = Heard(() =>
        {
            Log.Escaped("LotTerrainCommand", Thrown(() => throw new FetchException("Datafordeleren: HTTP 500.", 500, what: "Datafordeleren")));
            Log.Escaped("LotTerrainCommand", Thrown(() => throw new TerrainGridException("no points")));
            Log.Escaped("App startup", Thrown(() => throw new NullReferenceException()));
        });
        Assert.Equal(3, heard.Count);
        Assert.Matches(@"^time=\S+Z level=error msg=fault where=LotTerrainCommand type=Jega.Core.FetchException why=""Datafordeleren: HTTP 500."" stack=""\s*at .*Thrown", heard[0]);
        Assert.Matches(@"^time=\S+Z level=error msg=fault where=LotTerrainCommand type=Jega.Core.TerrainGridException why=""no points"" stack=", heard[1]);
        Assert.Matches(@"^time=\S+Z level=error msg=fault where=\""App startup\"" type=System.NullReferenceException .* stack=", heard[2]);
    }

    // Said once already (a reader went on without the part): the command's net still says it stopped, in one line.
    [Fact]
    public void A_failure_said_once_already_is_one_line_at_the_outermost_net_not_none()
    {
        var heard = Heard(() =>
        {
            using (Log.Op("refresh"))
            {
                Assert.True(Log.Once("part surroundings bad bytes"));
                Log.Escaped("RefreshCommand", Log.SaidOnceAs(new StoredDataException("bad bytes"), "part surroundings bad bytes"));
            }
            using (Log.Op("settings"))
            {
                Log.Escaped("SettingsCommand", Log.SaidOnceAs(new StoredDataException("bad bytes"), "part surroundings bad bytes"));
            }
        });
        Assert.Equal(2, heard.Count);
        Assert.Matches(@"^time=\S+Z level=error msg=failed op=\S+/refresh where=RefreshCommand type=Jega.Core.StoredDataException why=""bad bytes"" once=""part surroundings bad bytes""$", heard[0]);
        Assert.Matches(@"^time=\S+Z level=error msg=fault op=\S+/settings where=SettingsCommand type=Jega.Core.StoredDataException why=""bad bytes""", heard[1]);
    }

    [Fact]
    public void An_unreadable_answer_says_what_to_do_and_only_the_log_has_net_s_own_text()
    {
        var e = FetchException.Unreadable("Plandata", new System.Text.Json.JsonException("'<' is an invalid start of a value."));
        Assert.Equal($"{Texts.Fill(Resources.Strings.Fetch_Unreadable, "Plandata")}. {FetchAdvice.Changed}", e.Message);
        Assert.DoesNotContain("invalid start", e.Message);
        var line = Assert.Single(Heard(() => Log.Caught("Site Facts", e)));
        Assert.Contains(" what=Plandata ", line);
        Assert.EndsWith("detail=\"System.Text.Json.JsonException: '<' is an invalid start of a value.\"", line);
    }

    [Fact]
    public void The_log_never_throws_not_for_a_broken_exception_nor_a_writer_that_fails()
    {
        var heard = Heard(() => Log.Fault("test", new Broken()));
        Assert.Empty(heard);
        using (Log.Capture(_ => throw new IOException("disk full")))
        {
            Log.Error("stopped");
            Log.Caught("test", new InvalidOperationException("broke"));
        }
    }

    // Through Capture, which Write takes before Log.To in the same way: setting the global Log.To would race with any
    // test that listens through it.
    [Fact]
    public void The_log_never_throws_when_its_writer_throws_not_in_an_op_nor_a_step()
    {
        using (Log.Capture(_ => throw new IOException("disk full")))
        {
            using (Log.Op("address"))
            {
                Log.Info("search");
                Assert.Equal(3, Log.Step("compute", step =>
                {
                    step.Add("points", 3);
                    return 3;
                }));
                var thrown = Assert.Throws<InvalidOperationException>(() => Log.Step("draw", _ => throw new InvalidOperationException("refused")));
                Assert.Equal("refused", thrown.Message);
                Assert.Throws<Broken>(() => Log.Step("draw", _ => throw new Broken()));
            }
        }
    }

    [Fact]
    public void Numbers_are_written_with_a_point_whatever_the_machine_s_language()
    {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("da-DK");
        try
        {
            Assert.EndsWith("turn=20.215 mm=0.5 big=12345.5", Log.Line(At, "info", "x", [("turn", 20.215), ("mm", 0.5m), ("big", 12345.5f)]));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void A_message_written_with_numbers_has_them_as_the_fields_whatever_the_machine_s_language()
    {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("da-DK");
        try
        {
            var heard = Heard(() => Log.Info($"turned {20.215:0.###}° and {-0.0001:0.###} m off; {Log.Text($"{12345.5}")} mm"));
            Assert.EndsWith("level=info msg=\"turned 20.215° and 0 m off; 12345.5 mm\"", Assert.Single(heard));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void Every_level_s_message_has_its_numbers_as_the_fields_a_float_and_a_width_too()
    {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("da-DK");
        try
        {
            var heard = Heard(() =>
            {
                Log.Warn($"turned {20.215}");
                Log.Error($"off {-0.0001f:0.###} m, {20.215f}");
                Log.Info($"[{-0.0001,6:0.###}] [{20.215,7}] [{-0.0001m:0.###}]");
            });
            Assert.Equal(3, heard.Count);
            Assert.EndsWith("level=warn msg=\"turned 20.215\"", heard[0]);
            Assert.EndsWith("level=error msg=\"off 0 m, 20.215\"", heard[1]);
            Assert.EndsWith("level=info msg=\"[     0] [ 20.215] [0]\"", heard[2]);
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    // An async lambda given to Log.Step compiles (T = Task) but is timed only to its first await, and its line says it
    // went well even if the task fails later: async work goes to StepAsync. Read in the source, as no build warns.
    private static readonly System.Text.RegularExpressions.Regex AsyncStep =
        new(@"\bLog\.Step\s*(<[^>]*>)?\s*\(\s*""[^""]*""\s*,\s*async\b");

    [Fact]
    public void No_async_lambda_is_given_to_Log_Step()
    {
        Assert.Matches(AsyncStep, "Core.Log.Step(\"draw\", async step =>");
        Assert.DoesNotMatch(AsyncStep, "Core.Log.StepAsync(\"draw\", async step =>");
        Assert.Empty(SourceFiles().Where(f => AsyncStep.IsMatch(File.ReadAllText(f))).Select(Path.GetFileName));
    }

    // Jega's own code, src\ without obj\.
    internal static List<string> SourceFiles()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "src", "Jega.Core")))
        {
            dir = dir.Parent;
        }
        Assert.NotNull(dir);
        var files = Directory.EnumerateFiles(Path.Combine(dir!.FullName, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(files);
        return files;
    }

    // The one that swallows logs: a catch that doesn't throw on says in the log what it caught (Log, JegaLog), so a
    // failure is never lost without a trace. One that rightly says nothing says why where it is ("// Not logged: …");
    // the log itself can do neither, so it is here, by file and catch.
    private static readonly Dictionary<string, string> SaysNothing = new()
    {
        ["Log.cs: catch (Exception)"] = "the log must never be why something fails, and can't log its own failure",
        ["JegaLog.cs: catch (Exception)"] = "jega.log that can't be written: there is nowhere else to say it",
    };

    [Fact]
    public void Every_catch_that_swallows_logs()
    {
        Assert.Equal(["catch (IOException)"], Swallowing("try { } catch (IOException) { x = \"{\"; } // }"));
        Assert.Equal(["catch"], Swallowing("try { } catch { }"));
        Assert.Empty(Swallowing("try { } catch (Exception e) when (e is { Message: \"}\" }) { Core.Log.Fault(\"x\", e); }"));
        Assert.Empty(Swallowing("try { } catch (FormatException e) { throw new X(e); } catch { throw; }"));
        Assert.Empty(Swallowing("try { } catch (Exception e) when (JegaLog.Caught(e)) { }"));
        Assert.Empty(Swallowing("try { } catch (IOException)\n{\n    // Not logged: only a convenience.\n}"));
        Assert.Equal(["catch (Exception e)"], Swallowing("try { } catch (Exception e) { x = @\"a\"\"}\"; y = '}'; z = $\"{a}\"; }"));

        var found = SourceFiles().SelectMany(f => Swallowing(File.ReadAllText(f)).Select(c => $"{Path.GetFileName(f)}: {c}")).ToList();
        var unsaid = found.Where(c => !SaysNothing.ContainsKey(c)).ToList();
        Assert.True(unsaid.Count == 0, $"Swallowed without a word in the log:\n{string.Join("\n", unsaid)}");
        Assert.All(SaysNothing.Keys, k => Assert.Contains(k, found));
    }

    // A failure Revit's side logs as one goes through JegaLog.Caught, as Core's Fault or Caught straight would skip its
    // rule for Revit's refusals; at an outermost net through Log.Escaped, with the stack always. Read in the source, as
    // Revit can't run here. A method group, a using static or an alias of Log would get past a call's "(".
    private static readonly System.Text.RegularExpressions.Regex CoreCaught =
        new(@"\bLog\.(Fault|Caught)\b|\busing\s+(static\s+|\w+\s*=\s*)(global::)?(Jega\.)?Core\.Log\s*;");

    // The outermost nets, by file and how many: a new one is said here.
    private static readonly Dictionary<string, int> OutermostNets = new()
    {
        ["App.cs"] = 4,  // startup, a view activated, a document closed, shutdown
        ["JegaCommand.cs"] = 1,
        ["WorkDirectionCommand.cs"] = 1,  // the Refresh after Revit's rotation, past the command's own net
        ["TerrainLineUpdater.cs"] = 1,
        ["AddressWindow.cs"] = 1,  // the site facts' guard
    };

    [Fact]
    public void Revit_logs_a_failure_through_JegaLog_Caught_and_at_its_outermost_nets_Log_Escaped()
    {
        Assert.All(["Core.Log.Fault(\"x\", e);", "Jega.Core.Log.Caught (\"x\", e);", "Action<string, Exception> f = Core.Log.Caught;",
            "using static Jega.Core.Log;", "using static Core.Log;", "using L = Jega.Core.Log;", "using L = global::Jega.Core.Log;"],
            s => Assert.Matches(CoreCaught, s));
        Assert.All(["JegaLog.Caught(\"x\", e);", "Core.Log.Escaped(\"x\", e);", "Core.Log.Warn(\"x\");", "using Jega.Core;"],
            s => Assert.DoesNotMatch(CoreCaught, s));
        var revit = $"{Path.DirectorySeparatorChar}Jega.Revit{Path.DirectorySeparatorChar}";
        var jegaLog = Path.Combine("src", "Jega.Revit", "JegaLog.cs");
        var files = SourceFiles().Where(f => f.Contains(revit, StringComparison.Ordinal)).ToList();
        Assert.Contains(files, f => f.EndsWith(jegaLog, StringComparison.Ordinal));
        Assert.Empty(files.Where(f => !f.EndsWith(Path.DirectorySeparatorChar + jegaLog, StringComparison.Ordinal))
            .Where(f => CoreCaught.IsMatch(File.ReadAllText(f))).Select(Path.GetFileName));
        var nets = files.Select(f => (Name: Path.GetFileName(f), Count: System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(f), @"\bLog\.Escaped\(").Count))
            .Where(n => n.Count > 0).ToDictionary(n => n.Name, n => n.Count);
        Assert.Equal(OutermostNets.OrderBy(n => n.Key), nets.OrderBy(n => n.Key));
    }

    // Only the work's own cancel is quiet: a filter on the token for more than OperationCanceledException lets the real
    // failure of a search a newer one replaced go by unlogged, out of a task no one awaits.
    private static List<string> QuietOnCancel(string source) =>
        Catches(source).Where(c => c.Filter.Contains("IsCancellationRequested", StringComparison.Ordinal)
            && !c.Header.Contains("OperationCanceledException", StringComparison.Ordinal)).Select(c => c.Header).ToList();

    [Fact]
    public void A_catch_in_Revit_is_quiet_only_for_its_own_cancel()
    {
        Assert.Equal(["catch (Exception e)"], QuietOnCancel("try { } catch (Exception e) when (!cts.IsCancellationRequested && e is not OperationCanceledException) { JegaLog.Caught(\"x\", e); }"));
        Assert.Empty(QuietOnCancel("try { } catch (OperationCanceledException) when (cts.IsCancellationRequested) { }"));
        var revit = $"{Path.DirectorySeparatorChar}Jega.Revit{Path.DirectorySeparatorChar}";
        Assert.Empty(SourceFiles().Where(f => f.Contains(revit, StringComparison.Ordinal))
            .SelectMany(f => QuietOnCancel(File.ReadAllText(f)).Select(c => $"{Path.GetFileName(f)}: {c}")));
    }

    // Thrown on (also ExceptionDispatchInfo's Throw), or logged: Log, JegaLog, or the helpers that log for their callers
    // (SiteHub.Left, AddressFallback.Leave, SiteFactsFetch.JegaFault, SiteFetcher.FaultAside); or why not, said.
    private static readonly System.Text.RegularExpressions.Regex ThrowsOrLogs =
        new(@"\bthrow\b|\.Throw\(|\b(Log|JegaLog)\.\w+\(|\b(Left|Leave|JegaFault|FaultAside)\(|// Not logged: ");

    // Each catch (its header, spaces made one) whose filter and block neither throw, log nor say why not.
    private static List<string> Swallowing(string source) =>
        Catches(source).Where(c => !ThrowsOrLogs.IsMatch(c.Said)).Select(c => c.Header).ToList();

    // Each catch: its header (spaces made one), its filter (empty without one), and all of it to the block's end. Strings,
    // characters and comments are skipped for the braces.
    private static List<(string Header, string Filter, string Said)> Catches(string source)
    {
        var catches = new List<(string Header, string Filter, string Said)>();
        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(source, @"(?<![\w.])catch\b"))
        {
            var at = Skip(source, m.Index + m.Length);
            if (at < source.Length && source[at] == '(')
            {
                at = Skip(source, Closing(source, at, '(', ')') + 1);
            }
            var header = System.Text.RegularExpressions.Regex.Replace(source[m.Index..at].Trim(), @"\s+", " ");
            var filter = "";
            if (source.AsSpan(at).StartsWith("when"))
            {
                var end = Closing(source, source.IndexOf('(', at), '(', ')') + 1;
                filter = source[at..end];
                at = Skip(source, end);
            }
            if (at >= source.Length || source[at] != '{')
            {
                continue;
            }
            catches.Add((header, filter, source[m.Index..(Closing(source, at, '{', '}') + 1)]));
        }
        return catches;
    }

    private static int Skip(string s, int at)
    {
        while (at < s.Length && char.IsWhiteSpace(s[at]))
        {
            at++;
        }
        return at;
    }

    // The bracket closing the one at $at, past strings, characters and line comments.
    private static int Closing(string s, int at, char open, char close)
    {
        var depth = 0;
        for (var i = at; i < s.Length; i++)
        {
            switch (s[i])
            {
                case '"':
                    var verbatim = i > 0 && s[i - 1] == '@' || i > 1 && s[i - 1] == '$' && s[i - 2] == '@';
                    for (i++; i < s.Length; i++)
                    {
                        if (!verbatim && s[i] == '\\' || verbatim && s[i] == '"' && i + 1 < s.Length && s[i + 1] == '"')
                        {
                            i++;
                        }
                        else if (s[i] == '"')
                        {
                            break;
                        }
                    }
                    break;
                case '\'':
                    i = s.IndexOf('\'', i + (s[i + 1] == '\\' ? 3 : 2));
                    break;
                case '/' when i + 1 < s.Length && s[i + 1] == '/':
                    i = s.IndexOf('\n', i) is var end and >= 0 ? end : s.Length;
                    break;
                default:
                    depth += s[i] == open ? 1 : s[i] == close ? -1 : 0;
                    if (depth == 0)
                    {
                        return i;
                    }
                    break;
            }
        }
        return s.Length - 1;
    }

    private static List<string> Heard(Action act)
    {
        var heard = new List<string>();
        using (Log.Capture(heard.Add))
        {
            act();
        }
        return heard;
    }

    private static string OpOf(string line) => System.Text.RegularExpressions.Regex.Match(line, @" op=(\S+)").Groups[1].Value;

    // An exception as caught, with its stack trace.
    private static Exception Thrown(Action act)
    {
        try
        {
            act();
        }
        catch (Exception e)
        {
            return e;
        }
        throw new InvalidOperationException("didn't throw");
    }

    private sealed class Broken : Exception
    {
        public override string Message => throw new InvalidOperationException("no message");
    }
}
