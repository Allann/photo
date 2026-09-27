using System.Text.Json;

namespace Photo.Library.Services;

/// <summary>
/// One node of the subject taxonomy. Leaves carry the CLIP prompts that describe them; a category's
/// score is the sum of its children's, so a photo split between "Mountains" and "Lakes" still counts
/// as "Landscape". A category without children is itself a leaf (e.g. "Documents").
/// </summary>
public sealed record SubjectNode(string Id, string Icon, string[] Prompts, SubjectNode[] Children)
{
    public bool IsLeaf => Children.Length == 0;
}

/// <summary>
/// Photography-genre subjects shown under Library › Subjects. Every photo is scored against all leaves
/// at once (plus some catch-all "background" prompts), so similar subjects compete for a photo instead
/// of each passing its own fixed similarity threshold. Prompts are short captions in the style CLIP
/// was trained on; several phrasings per leaf are averaged. Negations ("no people") must not be used:
/// CLIP reads them as mentions.
/// </summary>
public static class SubjectTaxonomy
{
    /// <summary>Bump when the classification rules (not the prompts) change.</summary>
    const int RulesRevision = 3;

    static SubjectNode Leaf(string id, params string[] prompts) => new(id, "", prompts, []);
    static SubjectNode Category(string id, string icon, params SubjectNode[] children) => new(id, icon, [], children);

    public static IReadOnlyList<SubjectNode> Roots { get; } =
    [
        Category("people", "group",
            Leaf("portraits", "a portrait photo of a person", "a headshot of a man", "a headshot of a woman",
                "a photo of a woman posing for the camera", "a photo of a man posing for the camera",
                "a fashion photo of a model", "a black and white portrait", "a studio portrait with a dark background"),
            Leaf("groups", "a group photo of several people posing together", "a family photo",
                "a group of friends smiling at the camera", "a family gathering at home"),
            Leaf("kids", "a photo of a child", "a photo of a baby", "a photo of a toddler playing",
                "a photo of kids having fun"),
            Leaf("street", "a candid street photograph of people in a city", "people walking on a busy street",
                "black and white street photography", "pedestrians crossing a city street")),
        Category("events", "calendar",
            Leaf("weddings", "a wedding photo", "a bride and groom", "a bride in a white wedding dress",
                "a wedding ceremony"),
            Leaf("celebrations", "a birthday party", "people celebrating at a party", "a birthday cake with candles",
                "a christmas celebration", "friends raising their glasses at a dinner party"),
            Leaf("performance", "a musician performing on stage", "a concert with stage lights", "a band playing live music",
                "a dancer performing on stage")),
        Category("animals", "paw",
            Leaf("dogs", "a photo of a dog", "a photo of a puppy", "a dog playing outside"),
            Leaf("cats", "a photo of a cat", "a photo of a kitten", "a cat sleeping on a sofa"),
            Leaf("birds", "a photo of a bird", "a bird perched on a branch", "a bird in flight", "a photo of a seagull"),
            Leaf("wildlife", "a photo of a wild animal in nature", "a deer in the forest", "a fox in the wild",
                "a lion on the savanna", "an elephant in the wild", "a bear in the wilderness"),
            Leaf("farm_animals", "a photo of a horse", "cows grazing in a field", "a flock of sheep",
                "chickens on a farm"),
            Leaf("reptiles", "a photo of a lizard", "a photo of a snake", "a photo of a turtle", "a photo of a frog",
                "a photo of a gecko"),
            Leaf("marine", "an underwater photo of fish", "a coral reef underwater", "a photo of a dolphin",
                "a fish in an aquarium")),
        Category("macro", "flower",
            Leaf("insects", "a macro photo of an insect", "a close-up of a butterfly", "a bee on a flower",
                "a macro photo of a dragonfly", "a close-up of a beetle"),
            Leaf("spiders", "a macro photo of a spider", "a spider on its web", "a close-up of a jumping spider"),
            Leaf("flowers", "a close-up photo of a flower", "a macro photo of flower petals", "a bouquet of flowers",
                "a blooming rose", "a field of wildflowers"),
            Leaf("plants", "a close-up of green leaves", "a mushroom in the forest", "a close-up of moss and ferns",
                "a potted plant", "a close-up of a succulent"),
            Leaf("details", "a macro photo of water droplets", "an abstract close-up texture",
                "a macro photo of a small object", "a close-up of frost crystals")),
        Category("landscape", "mountain",
            Leaf("mountains", "a landscape photo of mountains", "snowy mountain peaks", "a mountain valley",
                "a hiking trail in the mountains"),
            Leaf("coast", "a photo of a beach", "ocean waves on the coast", "a rocky coastline", "a tropical beach"),
            Leaf("lakes_rivers", "a photo of a lake", "a river flowing through a valley", "a waterfall",
                "a calm lake reflecting trees"),
            Leaf("forests", "a photo of a forest", "a path through the woods", "tall trees in a forest",
                "autumn trees with colourful leaves"),
            Leaf("countryside", "green fields in the countryside", "rolling hills and farmland", "a wheat field",
                "a meadow in summer"),
            Leaf("desert", "a desert landscape", "sand dunes", "a canyon with red rocks"),
            Leaf("snow", "a snowy winter landscape", "trees covered in snow", "a frozen lake in winter"),
            Leaf("sunsets", "a sunset", "a sunrise over the horizon", "a golden sky at sunset",
                "the sun setting over the sea")),
        Category("night", "moon",
            Leaf("astro", "a photo of the milky way", "a starry night sky", "the northern lights",
                "a photo of the full moon", "star trails in the night sky"),
            Leaf("city_night", "a city at night with lights", "neon signs at night", "a street at night with street lights",
                "a long exposure of traffic lights at night"),
            Leaf("fireworks", "fireworks in the night sky", "a fireworks display")),
        Category("sky", "cloud",
            Leaf("clouds", "dramatic clouds in the sky", "a blue sky with white clouds", "storm clouds"),
            Leaf("weather", "a lightning strike", "a rainbow", "a foggy morning", "rain on a window")),
        Category("urban", "building",
            Leaf("cityscapes", "a city skyline", "an aerial view of a city", "a cityscape with skyscrapers"),
            Leaf("architecture", "a photo of a building's architecture", "a modern building facade",
                "an old historic building", "a bridge"),
            Leaf("landmarks", "a famous landmark", "a cathedral", "an ancient temple", "a castle", "a monument"),
            Leaf("interiors", "an interior photo of a room", "a living room", "a kitchen interior",
                "the inside of a church")),
        Category("food", "food",
            Leaf("meals", "a photo of a plate of food", "a delicious meal", "a restaurant dish", "a bowl of soup",
                "a pizza"),
            Leaf("desserts", "a photo of a dessert", "a slice of cake", "freshly baked bread and pastries", "ice cream"),
            Leaf("drinks", "a cup of coffee", "a glass of wine", "a cocktail", "a glass of beer"),
            Leaf("produce", "fresh fruit", "fresh vegetables at a market", "a bowl of fruit")),
        Category("sports", "trophy",
            Leaf("team_sports", "a soccer match", "a basketball game", "players on a sports field", "a rugby match"),
            Leaf("running_cycling", "a runner in a race", "a cyclist on a road bike", "a marathon", "a mountain biker"),
            Leaf("water_sports", "a surfer riding a wave", "a swimmer in a pool", "people kayaking", "a sailing race"),
            Leaf("winter_sports", "a skier on a slope", "a snowboarder", "ice skating", "an ice hockey game"),
            Leaf("motorsport", "a race car on a track", "a motorcycle race", "a rally car")),
        Category("vehicles", "car",
            Leaf("cars", "a photo of a car", "a classic car", "a sports car", "a car parked on a street"),
            Leaf("aircraft", "an airplane in the sky", "a plane at an airport", "a helicopter", "a view from an airplane window"),
            Leaf("boats", "a boat on the water", "a sailing ship", "boats in a harbour", "a ferry"),
            Leaf("trains", "a train", "a train station", "a steam locomotive", "a tram in a city"),
            Leaf("bikes", "a motorcycle", "a bicycle", "a scooter parked on the street")),
        new SubjectNode("art", "palette",
            ["a painting", "a digital illustration", "a drawing", "a sculpture", "a wood carving",
             "a computer generated image", "an abstract digital artwork"], []),
        new SubjectNode("documents", "file",
            ["a screenshot of a phone screen", "a screenshot of a computer screen", "a scanned document",
             "a photo of a receipt", "a page of printed text", "a handwritten note", "a whiteboard with writing",
             "a movie poster", "a poster with text"], []),
    ];

    /// <summary>
    /// Catch-all captions that soak up probability for photos that fit no subject, so a random
    /// snapshot isn't forced into whichever subject happens to be closest.
    /// </summary>
    public static readonly string[] BackgroundPrompts =
    [
        // Objects only: people-adjacent captions ("clothes", "a selfie", "a dark photo") steal portraits.
        "a photo of an everyday object", "a photo of household items on a table", "a product photo",
        "a photo of furniture", "a photo of tools", "a photo of a computer", "a photo of a wall",
        "a photo of a floor", "a photo of a cardboard box", "a photo of a workshop",
    ];

    static readonly Dictionary<string, SubjectNode> ById = Flatten().ToDictionary(n => n.Id);
    static readonly Dictionary<string, string> ParentById =
        Roots.SelectMany(r => r.Children.Select(c => (c.Id, Parent: r.Id))).ToDictionary(x => x.Id, x => x.Parent);

    /// <summary>Earlier releases' flat subject ids that were renamed.</summary>
    static readonly Dictionary<string, string> LegacyIds = new() { ["family"] = "groups", ["pets"] = "animals" };

    public static IEnumerable<SubjectNode> Flatten() => Roots.SelectMany(r => r.Children.Prepend(r));

    public static IEnumerable<SubjectNode> Leaves() => Flatten().Where(n => n.IsLeaf);

    public static SubjectNode? Find(string? id) =>
        id is null ? null : ById.GetValueOrDefault(LegacyIds.GetValueOrDefault(id, id));

    public static string? ParentOf(string id) => ParentById.GetValueOrDefault(id);

    /// <summary>A stable fingerprint of prompts and rules; files tagged with another version are reclassified.</summary>
    public static int Version { get; } = ComputeVersion();

    static int ComputeVersion()
    {
        // FNV-1a: string.GetHashCode is randomised per process.
        uint hash = 2166136261;
        void Add(string s)
        {
            foreach (char c in s) { hash ^= c; hash *= 16777619; }
            hash ^= 0x1f; hash *= 16777619;
        }
        Add(RulesRevision.ToString(System.Globalization.CultureInfo.InvariantCulture));
        foreach (var node in Flatten())
        {
            Add(node.Id);
            foreach (var p in node.Prompts) Add(p);
        }
        foreach (var p in BackgroundPrompts) Add(p);
        return (int)(hash & 0x7fffffff) | 1;
    }
}

/// <summary>Faces detected in a photo, reduced to what the People subjects need.</summary>
/// <param name="Count">Faces large enough to matter (not distant passers-by).</param>
/// <param name="LargestScale">sqrt(face area / image area) of the largest face: 0.1 ≈ a face 10% of the frame's size.</param>
public readonly record struct FaceSummary(int Count, float LargestScale)
{
    /// <summary>Faces smaller than this (relative scale) are background people and are ignored.</summary>
    public const float MinScale = 0.035f;

    public static FaceSummary FromBoxes(IEnumerable<(float Width, float Height)> faces, long imageWidth, long imageHeight)
    {
        double area = (double)imageWidth * imageHeight;
        if (area <= 0) return default;
        int count = 0;
        float largest = 0;
        foreach (var (w, h) in faces)
        {
            float scale = (float)Math.Sqrt(Math.Max(0, w) * Math.Max(0, h) / area);
            if (scale < MinScale) continue;
            count++;
            largest = Math.Max(largest, scale);
        }
        return new FaceSummary(count, largest);
    }
}

/// <summary>
/// Zero-shot CLIP classifier over the subject taxonomy, plus face-detection rules for the People leaves
/// (CLIP can't count faces, and the small bundled CLIP model is unreliable at "is this about a person").
/// </summary>
public sealed class SubjectClassifier
{
    /// <summary>CLIP's learned logit scale.</summary>
    const float LogitScale = 100f;
    /// <summary>When the background prompts take at least this share, the photo is about nothing in particular.</summary>
    const float BackgroundGate = 0.6f;
    /// <summary>Share (among subjects) the best subject needs to be assigned.</summary>
    public const float TopLeafThreshold = 0.2f;
    /// <summary>Share (among subjects) any further subject needs to be assigned.</summary>
    public const float LeafThreshold = 0.3f;
    /// <summary>Summed share of its sub-subjects for a category to be assigned when none of them is.</summary>
    public const float CategoryThreshold = 0.4f;
    /// <summary>Documents/art share from which detected faces no longer count as people in the photo.</summary>
    const float NotAPhotoShare = 0.45f;

    readonly float[][] _prototypes; // unit vectors: leaves first, then background prompts
    readonly string[] _leafIds;
    readonly Dictionary<string, int> _leafIndex;

    SubjectClassifier(float[][] prototypes, string[] leafIds)
    {
        _prototypes = prototypes;
        _leafIds = leafIds;
        _leafIndex = leafIds.Select((id, i) => (id, i)).ToDictionary(x => x.id, x => x.i);
    }

    public int Dimensions => _prototypes[0].Length;

    /// <summary>Builds prototypes from a text encoder (called once per session; a few hundred prompts).</summary>
    public static SubjectClassifier Build(Func<IReadOnlyList<string>, IReadOnlyList<float[]>> encode)
    {
        var leaves = SubjectTaxonomy.Leaves().ToList();
        var prompts = leaves.SelectMany(l => l.Prompts).Concat(SubjectTaxonomy.BackgroundPrompts).ToList();
        var vectors = encode(prompts).Select(Normalized).ToList();

        var prototypes = new List<float[]>();
        int next = 0;
        foreach (var leaf in leaves)
        {
            // Average the phrasings, then renormalise (CLIP's prompt-ensembling recipe).
            var mean = new float[vectors[0].Length];
            for (int p = 0; p < leaf.Prompts.Length; p++)
            {
                var v = vectors[next++];
                for (int d = 0; d < mean.Length; d++) mean[d] += v[d];
            }
            prototypes.Add(Normalized(mean));
        }
        // Background prompts stay separate classes: averaging unrelated captions gives a meaningless centre.
        while (next < vectors.Count) prototypes.Add(vectors[next++]);
        return new SubjectClassifier([.. prototypes], [.. leaves.Select(l => l.Id)]);
    }

    static float[] Normalized(float[] v)
    {
        float norm = MathF.Sqrt(v.Sum(x => x * x));
        return norm == 0 ? v : v.Select(x => x / norm).ToArray();
    }

    /// <summary>
    /// Subjects (leaves and categories) assigned to an image, each with its share of the subject
    /// probability. <paramref name="faces"/> is null when face detection couldn't run.
    /// </summary>
    public List<(string Id, float Score)> Classify(ReadOnlySpan<float> embedding, FaceSummary? faces)
    {
        if (embedding.Length != Dimensions) return [];
        float norm = 0;
        foreach (var x in embedding) norm += x * x;
        norm = MathF.Sqrt(norm);
        if (norm == 0) return [];

        var logits = new float[_prototypes.Length];
        float max = float.MinValue;
        for (int k = 0; k < _prototypes.Length; k++)
        {
            var proto = _prototypes[k];
            float dot = 0;
            for (int d = 0; d < proto.Length; d++) dot += proto[d] * embedding[d];
            logits[k] = LogitScale * dot / norm;
            max = Math.Max(max, logits[k]);
        }
        float sum = 0;
        for (int k = 0; k < logits.Length; k++) sum += logits[k] = MathF.Exp(logits[k] - max);

        // Softmax over subjects and background; the background only decides whether the photo is about
        // anything. Subjects then compete among themselves, so a portrait isn't lost to "a product photo".
        var shares = new float[_leafIds.Length];
        float subjectMass = 0;
        for (int i = 0; i < shares.Length; i++) subjectMass += shares[i] = logits[i] / sum;
        if (subjectMass > 1 - BackgroundGate)
            for (int i = 0; i < shares.Length; i++) shares[i] /= subjectMass;

        if (faces is { } f) ApplyFaceRules(shares, f);
        return Assign(shares, faces);
    }

    void ApplyFaceRules(float[] shares, FaceSummary faces)
    {
        ref float portraits = ref shares[_leafIndex["portraits"]];
        ref float groups = ref shares[_leafIndex["groups"]];
        // A face on a poster, book cover or painting doesn't make it a photo of people.
        bool picture = shares[_leafIndex["documents"]] >= NotAPhotoShare || shares[_leafIndex["art"]] >= NotAPhotoShare;

        // A portrait is one or two people whose face is a real part of the frame.
        if (faces.Count is 0 or > 2 || faces.LargestScale < 0.05f) portraits = 0;
        else if (faces.LargestScale >= 0.08f && !picture) portraits = Math.Max(portraits, 0.5f);

        // Three or more clear faces is a group whatever CLIP thinks; fewer than two can't be.
        if (faces.Count >= 3 && !picture) groups = Math.Max(groups, 0.5f);
        else if (faces.Count <= 1) groups = 0;
    }

    List<(string Id, float Score)> Assign(float[] shares, FaceSummary? faces)
    {
        var result = new List<(string, float)>();
        int top = 0;
        for (int i = 1; i < shares.Length; i++) if (shares[i] > shares[top]) top = i;

        var categoryScore = new Dictionary<string, float>();
        var categoryHasLeaf = new HashSet<string>();
        for (int i = 0; i < shares.Length; i++)
        {
            var id = _leafIds[i];
            var parent = SubjectTaxonomy.ParentOf(id);
            bool assigned = shares[i] >= LeafThreshold || (i == top && shares[i] >= TopLeafThreshold);
            if (assigned) result.Add((id, Math.Min(1f, shares[i])));
            if (parent is null) continue;
            categoryScore[parent] = categoryScore.GetValueOrDefault(parent) + shares[i];
            if (assigned) categoryHasLeaf.Add(parent);
        }
        foreach (var (category, score) in categoryScore)
        {
            if (categoryHasLeaf.Contains(category) || score >= CategoryThreshold)
                result.Add((category, Math.Min(1f, score)));
        }
        // A clearly visible face makes it a photo of people even when it's no particular kind of people photo.
        bool picture = result.Any(r => r.Item1 is "documents" or "art");
        if (faces is { Count: > 0, LargestScale: >= 0.05f } && !picture && !result.Any(r => r.Item1 == "people"))
            result.Add(("people", Math.Min(1f, categoryScore.GetValueOrDefault("people"))));
        return result;
    }
}

/// <summary>
/// Keeps <c>afile_subjects</c> current in the background: detects faces and classifies files whose
/// embedding changed since they were last tagged, and regenerates embeddings made by older preprocessing.
/// </summary>
public static class SubjectIndexer
{
    const int ClassifyBatch = 200;
    const int ReembedBatch = 64;

    static readonly object Gate = new();
    static bool _running, _pending;
    static SubjectClassifier? _classifier;
    static readonly object DetectorLock = new();
    static FaceEngine? _detector;
    static bool _detectorFailed;

    /// <summary>Raised after a batch of files was (re)classified.</summary>
    public const string UpdatedEvent = "subjects_updated";

    /// <summary>Request a pass; coalesces with one already running.</summary>
    public static void Schedule()
    {
        lock (Gate)
        {
            _pending = true;
            if (_running) return;
            _running = true;
        }
        _ = Task.Run(Loop);
    }

    static void Loop()
    {
        while (true)
        {
            lock (Gate)
            {
                if (!_pending)
                {
                    _running = false;
                    return;
                }
                _pending = false;
            }
            try { Run(); }
            catch (Exception e) { Log.Error($"Subject classification failed: {e.Message}"); }
        }
    }

    static void Run()
    {
        if (!AiEngine.Instance.IsLoaded) return;
        var classifier = _classifier ??= SubjectClassifier.Build(
            prompts => AiEngine.Instance.EncodeTexts(ImageSearchTextModel.Default, prompts));

        ClassifyPending(classifier);

        // Upgrade old embeddings a slice at a time so subjects keep improving while it runs.
        while (true)
        {
            List<FileId> stale;
            using (var conn = Database.Open())
            {
                stale = conn.Query("SELECT id FROM afiles WHERE embeds IS NOT NULL AND embeds_ver < ?1 AND file_type IN (1, 3) LIMIT ?2",
                    r => r.Id<FileId>(0), AiEngine.EmbeddingVersion, ReembedBatch);
            }
            if (stale.Count == 0) break;
            foreach (var id in stale)
            {
                try { AFile.GenerateEmbedding(id, force: true); }
                catch (Exception e)
                {
                    // Keep the old embedding rather than retrying this file forever.
                    Log.Error($"Failed to regenerate embedding for file {id}: {e.Message}");
                    using var conn = Database.Open();
                    conn.Exec("UPDATE afiles SET embeds_ver = ?1 WHERE id = ?2", AiEngine.EmbeddingVersion, id);
                }
            }
            ClassifyPending(classifier);
        }
    }

    static void ClassifyPending(SubjectClassifier classifier)
    {
        int version = SubjectTaxonomy.Version;
        while (true)
        {
            List<(FileId Id, string Name, byte[] Embeds, long? Faces, double? Scale)> rows;
            using (var conn = Database.Open())
            {
                rows = conn.Query("SELECT id, name, embeds, subject_faces, subject_face_scale FROM afiles WHERE embeds IS NOT NULL AND subjects_ver <> ?1 LIMIT ?2",
                    r => (r.Id<FileId>(0), r.S(1), r.Blob(2)!, r.LN(3), r.DN(4)), version, ClassifyBatch);
            }
            if (rows.Count == 0) return;

            // Face detection is the slow part, so it runs before the write transaction.
            var results = rows.Select(row =>
            {
                // CLIP reads a screenshot as whatever it shows (an app's layout becomes "players on a
                // sports field", a profile picture a portrait); the file name is far more reliable.
                if (IsScreenshotName(row.Name))
                    return (row.Id, Faces: (FaceSummary?)null, Subjects: new List<(string Id, float Score)> { ("documents", 1f) });
                FaceSummary? faces = row.Faces is { } n ? new FaceSummary((int)n, (float)(row.Scale ?? 0)) : DetectFaces(row.Id);
                return (row.Id, Faces: faces, Subjects: classifier.Classify(AFile.BlobToFloats(row.Embeds), faces));
            }).ToList();

            using (var conn = Database.Open())
            {
                using var tx = conn.Tx(immediate: true);
                foreach (var (id, faces, subjects) in results)
                {
                    conn.Exec("DELETE FROM afile_subjects WHERE file_id = ?1", id);
                    foreach (var (subject, score) in subjects)
                        conn.Exec("INSERT INTO afile_subjects (file_id, subject, score) VALUES (?1, ?2, ?3)", id, subject, score);
                    conn.Exec("UPDATE afiles SET subjects_ver = ?1, subject_faces = ?3, subject_face_scale = ?4 WHERE id = ?2",
                        version, id, faces?.Count, faces?.LargestScale);
                }
                tx.Commit();
            }
            Events.Emit(UpdatedEvent, null);
        }
    }

    /// <summary>Default screenshot names on Windows, macOS, Android and iOS ("Screenshot 2024-…", "Screen Shot …", "Screenshot_…").</summary>
    public static bool IsScreenshotName(string name) =>
        name.Contains("screenshot", StringComparison.OrdinalIgnoreCase)
        || name.Contains("screen shot", StringComparison.OrdinalIgnoreCase)
        || name.Contains("screen_shot", StringComparison.OrdinalIgnoreCase);

    /// <summary>Counts faces on the file's thumbnail; null when there's no thumbnail or no detector.</summary>
    public static FaceSummary? DetectFaces(FileId fileId)
    {
        if (AThumb.Fetch(fileId)?.ThumbData is not { } bytes) return null;
        lock (DetectorLock)
        {
            if (_detectorFailed) return null;
            try
            {
                if (_detector is null)
                {
                    var detector = new FaceEngine();
                    detector.LoadModels();
                    _detector = detector;
                }
                var (faces, (width, height)) = _detector.DetectFromBytes(bytes);
                return FaceSummary.FromBoxes(faces.Select(f => (f.Width, f.Height)), width, height);
            }
            catch (PhotoLibraryException e) when (_detector is null)
            {
                Log.Error($"Face detection for subjects unavailable: {e.Message}");
                _detectorFailed = true;
                return null;
            }
            catch (PhotoLibraryException e)
            {
                Log.Error($"Face detection failed for file {fileId}: {e.Message}");
                return null;
            }
        }
    }
}
