using System.Text.Json;
using Microsoft.Data.Sqlite;
using WikiMaths.ExternalRequiredAdapters.Wikipedia;
using WikiMaths.Models;
using WikiMaths.Ports.Secondary;

namespace WikiMaths.ExternalRequiredAdapters.Sqlite;

public sealed class SqliteMathDictionaryStore : IMathDictionaryStore
{
    private readonly string _connectionString;
    private readonly string _displayLocation;
    private readonly bool _isInMemory;
    private SqliteConnection? _inMemoryKeeperConnection;

    public SqliteMathDictionaryStore(string databaseFilePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseFilePath);

        _displayLocation = databaseFilePath;
        _isInMemory = false;

        var dir = Path.GetDirectoryName(databaseFilePath);
        if (!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);
        }

        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = databaseFilePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Default,
            Pooling = true
        }.ConnectionString;
    }

    private SqliteMathDictionaryStore(string connectionString, string displayLocation, bool isInMemory)
    {
        _connectionString = connectionString;
        _displayLocation = displayLocation;
        _isInMemory = isInMemory;
    }

    public static SqliteMathDictionaryStore CreateInMemory(string? instanceName = null)
    {
        var name = string.IsNullOrWhiteSpace(instanceName) ? $"wikimaths_{Guid.NewGuid():N}" : instanceName;
        var cs = $"Data Source={name};Mode=Memory;Cache=Shared";
        return new SqliteMathDictionaryStore(cs, $"memory://{name}", isInMemory: true);
    }

    public string Location => _displayLocation;

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        if (_isInMemory && _inMemoryKeeperConnection is null)
        {
            _inMemoryKeeperConnection = new SqliteConnection(_connectionString);
            await _inMemoryKeeperConnection.OpenAsync(cancellationToken).ConfigureAwait(false);
        }

        await using var conn = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS math_areas (
                area_key TEXT PRIMARY KEY,
                name TEXT NOT NULL,
                source_page_title TEXT NOT NULL,
                section_anchor TEXT NOT NULL,
                main_article_title TEXT NULL,
                wikipedia_url TEXT NOT NULL,
                top_level_description TEXT NOT NULL,
                base_terms_json TEXT NOT NULL,
                scraped_at_utc TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS math_terms (
                page_title TEXT PRIMARY KEY,
                term_kind TEXT NOT NULL,
                display_name TEXT NOT NULL,
                wikipedia_url TEXT NOT NULL,
                text_definition TEXT NOT NULL,
                markdown_definition TEXT NOT NULL,
                axioms_json TEXT NOT NULL,
                markdown_axioms_json TEXT NOT NULL,
                operations_json TEXT NOT NULL,
                markdown_operations_json TEXT NOT NULL,
                gloss_or_lead_section TEXT NOT NULL,
                is_gloss_fallback_to_lead INTEGER NOT NULL,
                toc_markdown TEXT NOT NULL,
                referenced_terms_json TEXT NOT NULL,
                areas_json TEXT NOT NULL,
                classification_confidence REAL NOT NULL,
                classification_source TEXT NOT NULL,
                scraped_at_utc TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS math_people (
                page_title TEXT PRIMARY KEY,
                name TEXT NOT NULL,
                wikipedia_url TEXT NOT NULL,
                summary TEXT NOT NULL,
                related_domain_titles_json TEXT NOT NULL,
                scraped_at_utc TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS person_relations (
                person_page_title TEXT NOT NULL,
                related_page_title TEXT NOT NULL,
                PRIMARY KEY (person_page_title, related_page_title)
            );

            CREATE TABLE IF NOT EXISTS math_publications (
                page_title TEXT PRIMARY KEY,
                title TEXT NOT NULL,
                wikipedia_url TEXT NOT NULL,
                summary TEXT NOT NULL,
                related_domain_titles_json TEXT NOT NULL,
                scraped_at_utc TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS other_topics (
                page_title TEXT PRIMARY KEY,
                title TEXT NOT NULL,
                wikipedia_url TEXT NOT NULL,
                summary TEXT NOT NULL,
                referenced_titles_json TEXT NOT NULL,
                scraped_at_utc TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS irrelevancies (
                page_title TEXT PRIMARY KEY,
                wikipedia_url TEXT NOT NULL,
                reason TEXT NOT NULL,
                confidence REAL NOT NULL,
                recorded_at_utc TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS crawl_bookmark (
                id INTEGER PRIMARY KEY CHECK (id = 1),
                bookmark_json TEXT NOT NULL,
                updated_at_utc TEXT NOT NULL
            );
            """;
        await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task UpsertTermAsync(MathTerm term, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(term);
        await using var conn = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO math_terms (
                page_title, term_kind, display_name, wikipedia_url,
                text_definition, markdown_definition,
                axioms_json, markdown_axioms_json,
                operations_json, markdown_operations_json,
                gloss_or_lead_section, is_gloss_fallback_to_lead,
                toc_markdown, referenced_terms_json, areas_json,
                classification_confidence, classification_source, scraped_at_utc
            ) VALUES (
                @pageTitle, @termKind, @displayName, @wikipediaUrl,
                @textDef, @mdDef,
                @axioms, @mdAxioms,
                @operations, @mdOperations,
                @glossOrLead, @isFallback,
                @tocMarkdown, @refTerms, @areas,
                @confidence, @source, @scrapedAt
            )
            ON CONFLICT(page_title) DO UPDATE SET
                term_kind = excluded.term_kind,
                display_name = excluded.display_name,
                wikipedia_url = excluded.wikipedia_url,
                text_definition = excluded.text_definition,
                markdown_definition = excluded.markdown_definition,
                axioms_json = excluded.axioms_json,
                markdown_axioms_json = excluded.markdown_axioms_json,
                operations_json = excluded.operations_json,
                markdown_operations_json = excluded.markdown_operations_json,
                gloss_or_lead_section = excluded.gloss_or_lead_section,
                is_gloss_fallback_to_lead = excluded.is_gloss_fallback_to_lead,
                toc_markdown = excluded.toc_markdown,
                referenced_terms_json = excluded.referenced_terms_json,
                areas_json = excluded.areas_json,
                classification_confidence = excluded.classification_confidence,
                classification_source = excluded.classification_source,
                scraped_at_utc = excluded.scraped_at_utc;
            """;

        cmd.Parameters.AddWithValue("@pageTitle", MathTerm.NormalizeKey(term.PageTitle));
        cmd.Parameters.AddWithValue("@termKind", term.Kind.ToString());
        cmd.Parameters.AddWithValue("@displayName", term.DisplayName);
        cmd.Parameters.AddWithValue("@wikipediaUrl", term.WikipediaUrl);
        cmd.Parameters.AddWithValue("@textDef", term.TextDefinition);
        cmd.Parameters.AddWithValue("@mdDef", term.MarkdownDefinition);
        cmd.Parameters.AddWithValue("@axioms", SerializeStringList(term.Axioms));
        cmd.Parameters.AddWithValue("@mdAxioms", SerializeStringList(term.MarkdownAxioms));
        cmd.Parameters.AddWithValue("@operations", SerializeStringList(term.Operations));
        cmd.Parameters.AddWithValue("@mdOperations", SerializeStringList(term.MarkdownOperations));
        cmd.Parameters.AddWithValue("@glossOrLead", term.GlossOrLeadSection);
        cmd.Parameters.AddWithValue("@isFallback", term.IsGlossFallbackToLead ? 1 : 0);
        cmd.Parameters.AddWithValue("@tocMarkdown", term.TableOfContentsMarkdown);
        cmd.Parameters.AddWithValue("@refTerms", SerializeStringList(term.ReferencedTermTitles));
        cmd.Parameters.AddWithValue("@areas", SerializeStringList(term.Areas));
        cmd.Parameters.AddWithValue("@confidence", term.ClassificationConfidence);
        cmd.Parameters.AddWithValue("@source", term.ClassificationSource);
        cmd.Parameters.AddWithValue("@scrapedAt", term.ScrapedAtUtc.ToString("O"));

        await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<MathTerm?> GetTermAsync(string pageTitle, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pageTitle);
        await using var conn = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT page_title, term_kind, display_name, wikipedia_url,
                   text_definition, markdown_definition,
                   axioms_json, markdown_axioms_json,
                   operations_json, markdown_operations_json,
                   gloss_or_lead_section, is_gloss_fallback_to_lead,
                   toc_markdown, referenced_terms_json, areas_json,
                   classification_confidence, classification_source, scraped_at_utc
            FROM math_terms
            WHERE page_title = @pageTitle COLLATE NOCASE;
            """;
        cmd.Parameters.AddWithValue("@pageTitle", MathTerm.NormalizeKey(pageTitle));

        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        return await reader.ReadAsync(cancellationToken).ConfigureAwait(false)
            ? ReadTerm(reader)
            : null;
    }

    public async Task<IReadOnlyList<MathTerm>> GetAllTermsAsync(CancellationToken cancellationToken = default)
    {
        await using var conn = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT page_title, term_kind, display_name, wikipedia_url,
                   text_definition, markdown_definition,
                   axioms_json, markdown_axioms_json,
                   operations_json, markdown_operations_json,
                   gloss_or_lead_section, is_gloss_fallback_to_lead,
                   toc_markdown, referenced_terms_json, areas_json,
                   classification_confidence, classification_source, scraped_at_utc
            FROM math_terms
            ORDER BY page_title;
            """;

        var list = new List<MathTerm>();
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            list.Add(ReadTerm(reader));
        }

        return list;
    }

    public Task<int> CountTermsAsync(CancellationToken cancellationToken = default) =>
        CountTableAsync("math_terms", cancellationToken);

    public async Task UpsertAreaAsync(MathArea area, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(area);
        await using var conn = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO math_areas (
                area_key, name, source_page_title, section_anchor,
                main_article_title, wikipedia_url, top_level_description,
                base_terms_json, scraped_at_utc
            ) VALUES (
                @areaKey, @name, @sourcePage, @anchor,
                @mainArticle, @url, @desc,
                @baseTerms, @scrapedAt
            )
            ON CONFLICT(area_key) DO UPDATE SET
                name = excluded.name,
                source_page_title = excluded.source_page_title,
                section_anchor = excluded.section_anchor,
                main_article_title = excluded.main_article_title,
                wikipedia_url = excluded.wikipedia_url,
                top_level_description = excluded.top_level_description,
                base_terms_json = excluded.base_terms_json,
                scraped_at_utc = excluded.scraped_at_utc;
            """;

        cmd.Parameters.AddWithValue("@areaKey", area.Key);
        cmd.Parameters.AddWithValue("@name", area.Name);
        cmd.Parameters.AddWithValue("@sourcePage", area.SourcePageTitle);
        cmd.Parameters.AddWithValue("@anchor", area.SectionAnchor);
        cmd.Parameters.AddWithValue("@mainArticle", (object?)area.MainArticleTitle ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@url", area.WikipediaUrl);
        cmd.Parameters.AddWithValue("@desc", area.TopLevelDescription);
        cmd.Parameters.AddWithValue("@baseTerms", SerializeStringList(area.BaseTerms));
        cmd.Parameters.AddWithValue("@scrapedAt", area.ScrapedAtUtc.ToString("O"));

        await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<MathArea?> GetAreaAsync(string areaKey, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(areaKey);
        await using var conn = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT name, source_page_title, section_anchor, main_article_title,
                   wikipedia_url, top_level_description, base_terms_json, scraped_at_utc
            FROM math_areas
            WHERE area_key = @areaKey COLLATE NOCASE;
            """;
        cmd.Parameters.AddWithValue("@areaKey", areaKey);

        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        return await reader.ReadAsync(cancellationToken).ConfigureAwait(false)
            ? ReadArea(reader)
            : null;
    }

    public async Task<IReadOnlyList<MathArea>> GetAllAreasAsync(CancellationToken cancellationToken = default)
    {
        await using var conn = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT name, source_page_title, section_anchor, main_article_title,
                   wikipedia_url, top_level_description, base_terms_json, scraped_at_utc
            FROM math_areas
            ORDER BY name;
            """;

        var list = new List<MathArea>();
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            list.Add(ReadArea(reader));
        }

        return list;
    }

    public Task<int> CountAreasAsync(CancellationToken cancellationToken = default) =>
        CountTableAsync("math_areas", cancellationToken);

    public async Task UpsertPersonAsync(MathPerson person, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(person);
        var normTitle = MathTerm.NormalizeKey(person.PageTitle);

        await using var conn = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var tx = await conn.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        await using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = (SqliteTransaction)tx;
            cmd.CommandText = """
                INSERT INTO math_people (page_title, name, wikipedia_url, summary, related_domain_titles_json, scraped_at_utc)
                VALUES (@pageTitle, @name, @url, @summary, @related, @scrapedAt)
                ON CONFLICT(page_title) DO UPDATE SET
                    name = excluded.name,
                    wikipedia_url = excluded.wikipedia_url,
                    summary = excluded.summary,
                    related_domain_titles_json = excluded.related_domain_titles_json,
                    scraped_at_utc = excluded.scraped_at_utc;
                """;
            cmd.Parameters.AddWithValue("@pageTitle", normTitle);
            cmd.Parameters.AddWithValue("@name", person.Name);
            cmd.Parameters.AddWithValue("@url", person.WikipediaUrl);
            cmd.Parameters.AddWithValue("@summary", person.Summary);
            cmd.Parameters.AddWithValue("@related", SerializeStringList(person.RelatedDomainTitles));
            cmd.Parameters.AddWithValue("@scrapedAt", person.ScrapedAtUtc.ToString("O"));
            await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        await using (var del = conn.CreateCommand())
        {
            del.Transaction = (SqliteTransaction)tx;
            del.CommandText = "DELETE FROM person_relations WHERE person_page_title = @person;";
            del.Parameters.AddWithValue("@person", normTitle);
            await del.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        foreach (var related in person.RelatedDomainTitles.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            await using var relCmd = conn.CreateCommand();
            relCmd.Transaction = (SqliteTransaction)tx;
            relCmd.CommandText = """
                INSERT OR IGNORE INTO person_relations (person_page_title, related_page_title)
                VALUES (@person, @related);
                """;
            relCmd.Parameters.AddWithValue("@person", normTitle);
            relCmd.Parameters.AddWithValue("@related", MathTerm.NormalizeKey(related));
            await relCmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<MathPerson?> GetPersonAsync(string pageTitle, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pageTitle);
        await using var conn = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT page_title, name, wikipedia_url, summary, related_domain_titles_json, scraped_at_utc
            FROM math_people
            WHERE page_title = @pageTitle COLLATE NOCASE;
            """;
        cmd.Parameters.AddWithValue("@pageTitle", MathTerm.NormalizeKey(pageTitle));

        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        return await reader.ReadAsync(cancellationToken).ConfigureAwait(false)
            ? ReadPerson(reader)
            : null;
    }

    public async Task<IReadOnlyList<MathPerson>> GetAllPeopleAsync(CancellationToken cancellationToken = default)
    {
        await using var conn = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT page_title, name, wikipedia_url, summary, related_domain_titles_json, scraped_at_utc
            FROM math_people
            ORDER BY name;
            """;

        var list = new List<MathPerson>();
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            list.Add(ReadPerson(reader));
        }

        return list;
    }

    public Task<int> CountPeopleAsync(CancellationToken cancellationToken = default) =>
        CountTableAsync("math_people", cancellationToken);

    public async Task UpsertPublicationAsync(MathPublication publication, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(publication);
        await using var conn = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO math_publications (page_title, title, wikipedia_url, summary, related_domain_titles_json, scraped_at_utc)
            VALUES (@pageTitle, @title, @url, @summary, @related, @scrapedAt)
            ON CONFLICT(page_title) DO UPDATE SET
                title = excluded.title,
                wikipedia_url = excluded.wikipedia_url,
                summary = excluded.summary,
                related_domain_titles_json = excluded.related_domain_titles_json,
                scraped_at_utc = excluded.scraped_at_utc;
            """;
        cmd.Parameters.AddWithValue("@pageTitle", MathTerm.NormalizeKey(publication.PageTitle));
        cmd.Parameters.AddWithValue("@title", publication.Title);
        cmd.Parameters.AddWithValue("@url", publication.WikipediaUrl);
        cmd.Parameters.AddWithValue("@summary", publication.Summary);
        cmd.Parameters.AddWithValue("@related", SerializeStringList(publication.RelatedDomainTitles));
        cmd.Parameters.AddWithValue("@scrapedAt", publication.ScrapedAtUtc.ToString("O"));
        await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<MathPublication?> GetPublicationAsync(string pageTitle, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pageTitle);
        await using var conn = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT page_title, title, wikipedia_url, summary, related_domain_titles_json, scraped_at_utc
            FROM math_publications
            WHERE page_title = @pageTitle COLLATE NOCASE;
            """;
        cmd.Parameters.AddWithValue("@pageTitle", MathTerm.NormalizeKey(pageTitle));

        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        return await reader.ReadAsync(cancellationToken).ConfigureAwait(false)
            ? ReadPublication(reader)
            : null;
    }

    public async Task<IReadOnlyList<MathPublication>> GetAllPublicationsAsync(CancellationToken cancellationToken = default)
    {
        await using var conn = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT page_title, title, wikipedia_url, summary, related_domain_titles_json, scraped_at_utc
            FROM math_publications
            ORDER BY title;
            """;

        var list = new List<MathPublication>();
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            list.Add(ReadPublication(reader));
        }

        return list;
    }

    public Task<int> CountPublicationsAsync(CancellationToken cancellationToken = default) =>
        CountTableAsync("math_publications", cancellationToken);

    public async Task UpsertOtherTopicAsync(OtherMathTopic topic, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(topic);
        await using var conn = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO other_topics (page_title, title, wikipedia_url, summary, referenced_titles_json, scraped_at_utc)
            VALUES (@pageTitle, @title, @url, @summary, @refs, @scrapedAt)
            ON CONFLICT(page_title) DO UPDATE SET
                title = excluded.title,
                wikipedia_url = excluded.wikipedia_url,
                summary = excluded.summary,
                referenced_titles_json = excluded.referenced_titles_json,
                scraped_at_utc = excluded.scraped_at_utc;
            """;
        cmd.Parameters.AddWithValue("@pageTitle", MathTerm.NormalizeKey(topic.PageTitle));
        cmd.Parameters.AddWithValue("@title", topic.Title);
        cmd.Parameters.AddWithValue("@url", topic.WikipediaUrl);
        cmd.Parameters.AddWithValue("@summary", topic.Summary);
        cmd.Parameters.AddWithValue("@refs", SerializeStringList(topic.ReferencedTitles));
        cmd.Parameters.AddWithValue("@scrapedAt", topic.ScrapedAtUtc.ToString("O"));
        await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<OtherMathTopic?> GetOtherTopicAsync(string pageTitle, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pageTitle);
        await using var conn = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT page_title, title, wikipedia_url, summary, referenced_titles_json, scraped_at_utc
            FROM other_topics
            WHERE page_title = @pageTitle COLLATE NOCASE;
            """;
        cmd.Parameters.AddWithValue("@pageTitle", MathTerm.NormalizeKey(pageTitle));

        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        return await reader.ReadAsync(cancellationToken).ConfigureAwait(false)
            ? ReadOtherTopic(reader)
            : null;
    }

    public async Task<IReadOnlyList<OtherMathTopic>> GetAllOtherTopicsAsync(CancellationToken cancellationToken = default)
    {
        await using var conn = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT page_title, title, wikipedia_url, summary, referenced_titles_json, scraped_at_utc
            FROM other_topics
            ORDER BY title;
            """;

        var list = new List<OtherMathTopic>();
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            list.Add(ReadOtherTopic(reader));
        }

        return list;
    }

    public Task<int> CountOtherTopicsAsync(CancellationToken cancellationToken = default) =>
        CountTableAsync("other_topics", cancellationToken);

    public async Task UpsertIrrelevancyAsync(IrrelevantPage irrelevancy, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(irrelevancy);
        await using var conn = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO irrelevancies (page_title, wikipedia_url, reason, confidence, recorded_at_utc)
            VALUES (@pageTitle, @url, @reason, @confidence, @recordedAt)
            ON CONFLICT(page_title) DO UPDATE SET
                wikipedia_url = excluded.wikipedia_url,
                reason = excluded.reason,
                confidence = excluded.confidence,
                recorded_at_utc = excluded.recorded_at_utc;
            """;
        cmd.Parameters.AddWithValue("@pageTitle", MathTerm.NormalizeKey(irrelevancy.PageTitle));
        cmd.Parameters.AddWithValue("@url", irrelevancy.WikipediaUrl);
        cmd.Parameters.AddWithValue("@reason", irrelevancy.Reason);
        cmd.Parameters.AddWithValue("@confidence", irrelevancy.Confidence);
        cmd.Parameters.AddWithValue("@recordedAt", irrelevancy.RecordedAtUtc.ToString("O"));
        await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> IsIrrelevantAsync(string pageTitle, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pageTitle);
        await using var conn = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT 1 FROM irrelevancies WHERE page_title = @pageTitle COLLATE NOCASE LIMIT 1;";
        cmd.Parameters.AddWithValue("@pageTitle", MathTerm.NormalizeKey(pageTitle));
        var result = await cmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return result is not null;
    }

    public async Task<IReadOnlyList<IrrelevantPage>> GetAllIrrelevanciesAsync(CancellationToken cancellationToken = default)
    {
        await using var conn = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT page_title, wikipedia_url, reason, confidence, recorded_at_utc
            FROM irrelevancies
            ORDER BY page_title;
            """;

        var list = new List<IrrelevantPage>();
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            list.Add(new IrrelevantPage(
                reader.GetString(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetDouble(3),
                DateTimeOffset.Parse(reader.GetString(4))));
        }

        return list;
    }

    public Task<int> CountIrrelevanciesAsync(CancellationToken cancellationToken = default) =>
        CountTableAsync("irrelevancies", cancellationToken);

    public async Task SaveBookmarkAsync(CrawlBookmark bookmark, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(bookmark);
        var dto = CrawlBookmarkDto.FromDomain(bookmark);
        var json = JsonSerializer.Serialize(dto, AdapterJsonContext.Default.CrawlBookmarkDto);

        await using var conn = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO crawl_bookmark (id, bookmark_json, updated_at_utc)
            VALUES (1, @json, @updatedAt)
            ON CONFLICT(id) DO UPDATE SET
                bookmark_json = excluded.bookmark_json,
                updated_at_utc = excluded.updated_at_utc;
            """;
        cmd.Parameters.AddWithValue("@json", json);
        cmd.Parameters.AddWithValue("@updatedAt", bookmark.UpdatedAtUtc.ToString("O"));
        await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<CrawlBookmark?> LoadBookmarkAsync(CancellationToken cancellationToken = default)
    {
        await using var conn = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT bookmark_json FROM crawl_bookmark WHERE id = 1;";
        var raw = await cmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) as string;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var dto = JsonSerializer.Deserialize(raw, AdapterJsonContext.Default.CrawlBookmarkDto);
        return dto?.ToDomain();
    }

    public async Task ClearBookmarkAsync(CancellationToken cancellationToken = default)
    {
        await using var conn = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM crawl_bookmark;";
        await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task<int> CountTableAsync(string tableName, CancellationToken cancellationToken)
    {
        await using var conn = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = $"SELECT COUNT(*) FROM {tableName};";
        var result = await cmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return Convert.ToInt32(result);
    }

    private async Task<SqliteConnection> OpenConnectionAsync(CancellationToken cancellationToken)
    {
        var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(cancellationToken).ConfigureAwait(false);

        if (!_isInMemory)
        {
            await using var pragma = conn.CreateCommand();
            pragma.CommandText = "PRAGMA journal_mode = WAL; PRAGMA synchronous = NORMAL; PRAGMA busy_timeout = 5000;";
            await pragma.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        return conn;
    }

    private static string SerializeStringList(IReadOnlyList<string> items) =>
        JsonSerializer.Serialize(items is List<string> l ? l : [.. items], AdapterJsonContext.Default.ListString);

    private static IReadOnlyList<string> DeserializeStringList(string json) =>
        JsonSerializer.Deserialize(json, AdapterJsonContext.Default.ListString) ?? [];

    private static MathTerm ReadTerm(SqliteDataReader r)
    {
        var kind = Enum.TryParse<TermKind>(r.GetString(1), ignoreCase: true, out var parsed)
            ? parsed
            : TermKind.Object;

        return MathTerm.Create(
            kind: kind,
            pageTitle: r.GetString(0),
            displayName: r.GetString(2),
            wikipediaUrl: r.GetString(3),
            textDefinition: r.GetString(4),
            markdownDefinition: r.GetString(5),
            axioms: DeserializeStringList(r.GetString(6)),
            markdownAxioms: DeserializeStringList(r.GetString(7)),
            operations: DeserializeStringList(r.GetString(8)),
            markdownOperations: DeserializeStringList(r.GetString(9)),
            glossOrLeadSection: r.GetString(10),
            isGlossFallbackToLead: r.GetInt32(11) != 0,
            tableOfContentsMarkdown: r.GetString(12),
            referencedTermTitles: DeserializeStringList(r.GetString(13)),
            areas: DeserializeStringList(r.GetString(14)),
            scrapedAtUtc: DateTimeOffset.Parse(r.GetString(17)),
            classificationConfidence: r.GetDouble(15),
            classificationSource: r.GetString(16));
    }

    private static MathArea ReadArea(SqliteDataReader r) => new(
        Name: r.GetString(0),
        SourcePageTitle: r.GetString(1),
        SectionAnchor: r.GetString(2),
        MainArticleTitle: r.IsDBNull(3) ? null : r.GetString(3),
        WikipediaUrl: r.GetString(4),
        TopLevelDescription: r.GetString(5),
        BaseTerms: DeserializeStringList(r.GetString(6)),
        ScrapedAtUtc: DateTimeOffset.Parse(r.GetString(7)));

    private static MathPerson ReadPerson(SqliteDataReader r) => new(
        PageTitle: r.GetString(0),
        Name: r.GetString(1),
        WikipediaUrl: r.GetString(2),
        Summary: r.GetString(3),
        RelatedDomainTitles: DeserializeStringList(r.GetString(4)),
        ScrapedAtUtc: DateTimeOffset.Parse(r.GetString(5)));

    private static MathPublication ReadPublication(SqliteDataReader r) => new(
        PageTitle: r.GetString(0),
        Title: r.GetString(1),
        WikipediaUrl: r.GetString(2),
        Summary: r.GetString(3),
        RelatedDomainTitles: DeserializeStringList(r.GetString(4)),
        ScrapedAtUtc: DateTimeOffset.Parse(r.GetString(5)));

    private static OtherMathTopic ReadOtherTopic(SqliteDataReader r) => new(
        PageTitle: r.GetString(0),
        Title: r.GetString(1),
        WikipediaUrl: r.GetString(2),
        Summary: r.GetString(3),
        ReferencedTitles: DeserializeStringList(r.GetString(4)),
        ScrapedAtUtc: DateTimeOffset.Parse(r.GetString(5)));

    public void Dispose()
    {
        _inMemoryKeeperConnection?.Dispose();
        _inMemoryKeeperConnection = null;
    }

    public async ValueTask DisposeAsync()
    {
        if (_inMemoryKeeperConnection is not null)
        {
            await _inMemoryKeeperConnection.DisposeAsync().ConfigureAwait(false);
            _inMemoryKeeperConnection = null;
        }
    }
}
