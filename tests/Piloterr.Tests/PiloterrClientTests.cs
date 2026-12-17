using System.Net;
using System.Text;
using System.Text.Json;
using Piloterr;
using Xunit;

namespace Piloterr.Tests;

public sealed class PiloterrClientTests
{
    private sealed class RecordingHandler : HttpMessageHandler
    {
        public List<(HttpRequestMessage Request, string? Body)> Requests { get; } = new();

        public Func<HttpRequestMessage, HttpResponseMessage> Responder { get; set; } = _ => Json(200, "{\"ok\":true}");

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add((request, body));
            return Responder(request);
        }
    }

    private static HttpResponseMessage Json(int status, string body) => new((HttpStatusCode)status)
    {
        Content = new StringContent(body, Encoding.UTF8, "application/json"),
    };

    private readonly RecordingHandler _handler = new();
    private readonly PiloterrClient _client;

    public PiloterrClientTests()
    {
        _client = new PiloterrClient(new PiloterrClientOptions
        {
            ApiKey = "test-key",
            HttpClient = new HttpClient(_handler),
            RetryDelay = TimeSpan.FromMilliseconds(1),
        });
    }

    private PiloterrClient ClientWithBaseUrl(string baseUrl) =>
        new(new PiloterrClientOptions { ApiKey = "k", BaseUrl = baseUrl, HttpClient = new HttpClient(_handler) });

    [Fact]
    public void RequiresApiKey()
    {
        Environment.SetEnvironmentVariable("PILOTERR_API_KEY", null);
        Assert.Throws<PiloterrConfigurationException>(() => new PiloterrClient());
        Assert.Throws<PiloterrConfigurationException>(() => new PiloterrClient(new PiloterrClientOptions { ApiKey = "   " }));
        Assert.Throws<PiloterrConfigurationException>(() => new PiloterrClient(new PiloterrClientOptions { ApiKey = "k", BaseUrl = "ftp://x" }));
    }

    [Fact]
    public async Task FeaturedOperation()
    {
        _handler.Responder = _ => Json(200, "{\"hello\":\"world\"}");
        var response = await _client.AmazonProductAsync(new AmazonProductParams { Query = "B09DFCB66S" });
        Assert.Equal("world", response.Json.GetProperty("hello").GetString());
        var request = _handler.Requests[0].Request;
        Assert.Equal("GET", request.Method.Method);
        Assert.Equal("https://api.piloterr.com/v2/amazon/product", request.RequestUri!.GetLeftPart(UriPartial.Path));
        Assert.Equal("test-key", request.Headers.GetValues("x-api-key").Single());
        Assert.StartsWith("piloterr-dotnet/", string.Join(" ", request.Headers.GetValues("User-Agent")));
    }

    [Fact]
    public async Task QuerySerialization()
    {
        using var client = ClientWithBaseUrl("https://example.test/");
        await client.RequestAsync("GET", "/v1/anything", new Dictionary<string, object?>
        {
            ["text"] = "a b&c",
            ["flag"] = false,
            ["count"] = 0,
            ["ratio"] = 1.5,
            ["whole"] = 2.0,
            ["list"] = new[] { "x", "y" },
            ["nothing"] = null,
        });
        Assert.Equal(
            "https://example.test/v1/anything?text=a%20b%26c&flag=false&count=0&ratio=1.5&whole=2&list=x&list=y",
            _handler.Requests[0].Request.RequestUri!.AbsoluteUri);
    }

    [Fact]
    public async Task PostSendsJsonBody()
    {
        await _client.RequestAsync("POST", "/v1/anything", new Dictionary<string, object?> { ["query"] = "x", ["page"] = 2, ["gone"] = null });
        var (request, body) = _handler.Requests[0];
        Assert.Equal("POST", request.Method.Method);
        Assert.Equal("application/json", request.Content!.Headers.ContentType!.MediaType);
        Assert.Equal("{\"query\":\"x\",\"page\":2}", body);
        Assert.Equal(string.Empty, request.RequestUri!.Query);
    }

    [Fact]
    public async Task PostKeepsGlobalParametersInQuery()
    {
        await _client.RequestAsync("POST", "/v1/anything", new Dictionary<string, object?> { ["query"] = "x", ["is_async"] = true, ["fields"] = "a" });
        var (request, body) = _handler.Requests[0];
        Assert.Equal("{\"query\":\"x\"}", body);
        Assert.Equal("?is_async=true&fields=a", request.RequestUri!.Query);
    }

    [Fact]
    public async Task PathParameters()
    {
        await _client.RequestAsync("GET", "/v1/items/{id}", new Dictionary<string, object?> { ["id"] = "a/b c" });
        Assert.Equal("https://api.piloterr.com/v1/items/a%2Fb%20c", _handler.Requests[0].Request.RequestUri!.AbsoluteUri);
        await Assert.ThrowsAsync<PiloterrSerializationException>(() => _client.RequestAsync("GET", "/v1/items/{id}"));
    }

    [Fact]
    public async Task UnsupportedMethod()
    {
        await Assert.ThrowsAsync<PiloterrConfigurationException>(() => _client.FinderChewyProductsAsync(new FinderChewyProductsParams(), new RequestOptions { Method = "POST" }));
    }

    [Fact]
    public async Task DualOperationCanUsePost()
    {
        await _client.AbcnetauArticleAsync(new AbcnetauArticleParams { Query = "https://www.abc.net.au/news/2026-12-06/nsw-we-are-one-hanukkah-event-honour-bondi-terror-attack-victims/107467442" }, new RequestOptions { Method = "POST" });
        var (request, body) = _handler.Requests[0];
        Assert.Equal("POST", request.Method.Method);
        Assert.Equal(JsonValueKind.Object, JsonDocument.Parse(body!).RootElement.ValueKind);
    }

    [Fact]
    public async Task EveryEndpoint()
    {
        var calls = new Dictionary<string, Func<Task<ApiResponse>>>
        {
            ["abcnetau_article"] = () => _client.AbcnetauArticleAsync(new AbcnetauArticleParams { Query = "https://www.abc.net.au/news/2026-12-06/nsw-we-are-one-hanukkah-event-honour-bondi-terror-attack-victims/107467442" }),
            ["abcnetau_search"] = () => _client.AbcnetauSearchAsync(new AbcnetauSearchParams()),
            ["aboutyou_product"] = () => _client.AboutyouProductAsync(new AboutyouProductParams { Query = "test" }),
            ["aboutyou_search"] = () => _client.AboutyouSearchAsync(new AboutyouSearchParams { Query = "suede bloom" }),
            ["action_product"] = () => _client.ActionProductAsync(new ActionProductParams { Query = "3216159" }),
            ["action_search"] = () => _client.ActionSearchAsync(new ActionSearchParams { Query = "meuble" }),
            ["actuenvironnement_article"] = () => _client.ActuenvironnementArticleAsync(new ActuenvironnementArticleParams { Query = "https://www.actu-environnement.com/dossier-actu/dossier-actu-scenario-energie-RTE-ademe-Negawatt-137" }),
            ["actuenvironnement_search"] = () => _client.ActuenvironnementSearchAsync(new ActuenvironnementSearchParams()),
            ["adidas_product"] = () => _client.AdidasProductAsync(new AdidasProductParams { Query = "test" }),
            ["adidas_search"] = () => _client.AdidasSearchAsync(new AdidasSearchParams { Query = "test" }),
            ["aeromotors_product"] = () => _client.AeromotorsProductAsync(new AeromotorsProductParams { Query = "https://aeromotors.fi/tuote/2990402/80303-fae" }),
            ["aeromotors_search"] = () => _client.AeromotorsSearchAsync(new AeromotorsSearchParams { Query = "bosch" }),
            ["aida_search"] = () => _client.AidaSearchAsync(new AidaSearchParams()),
            ["aldi_product"] = () => _client.AldiProductAsync(new AldiProductParams { Query = "fiches-produits/filets-danchois-marines-6806.html" }),
            ["aldi_search"] = () => _client.AldiSearchAsync(new AldiSearchParams { Query = "produits/viande-poisson/poisson-crustace.html" }),
            ["alibaba_product"] = () => _client.AlibabaProductAsync(new AlibabaProductParams { Query = "https://www.alibaba.com/product-detail/Custom-Neon-Light-Acrylic-Neon-Sign_1601175379813.html" }),
            ["alibaba_search"] = () => _client.AlibabaSearchAsync(new AlibabaSearchParams { Query = "neon" }),
            ["aliexpress_product"] = () => _client.AliexpressProductAsync(new AliexpressProductParams { Query = "https://www.aliexpress.com/item/1005009517624640.html" }),
            ["aliexpress_product_reviews"] = () => _client.AliexpressProductReviewsAsync(new AliexpressProductReviewsParams { Query = "1005001388303149" }),
            ["aliexpress_search"] = () => _client.AliexpressSearchAsync(new AliexpressSearchParams { Query = "meta" }),
            ["aliexpress_store_product"] = () => _client.AliexpressStoreProductAsync(new AliexpressStoreProductParams { Query = "https://www.aliexpress.com/store/1101705614" }),
            ["aljazeera_article"] = () => _client.AljazeeraArticleAsync(new AljazeeraArticleParams { Query = "https://www.aljazeera.com/news/2026/12/6/israel-kills-fifth-hamas-chief-highlighting-gazas-ceasefire-trap-zone" }),
            ["aljazeera_search"] = () => _client.AljazeeraSearchAsync(new AljazeeraSearchParams()),
            ["allegro_product"] = () => _client.AllegroProductAsync(new AllegroProductParams { Query = "https://allegro.pl/produkt/slug-uuid?offerId=123" }),
            ["allegro_search"] = () => _client.AllegroSearchAsync(new AllegroSearchParams { Query = "mufowa" }),
            ["almonitor_article"] = () => _client.AlmonitorArticleAsync(new AlmonitorArticleParams { Query = "https://www.al-monitor.com/originals/2026/12/lebanons-aoun-warns-against-escalation-after-pro-hezbollah-protests" }),
            ["almonitor_search"] = () => _client.AlmonitorSearchAsync(new AlmonitorSearchParams()),
            ["amazon_product"] = () => _client.AmazonProductAsync(new AmazonProductParams { Query = "B09DFCB66S" }),
            ["amazon_product_offer"] = () => _client.AmazonProductOfferAsync(new AmazonProductOfferParams { Query = "B093C9B1HK" }),
            ["amazon_search"] = () => _client.AmazonSearchAsync(new AmazonSearchParams { Query = "playstation 5" }),
            ["apartments_property"] = () => _client.ApartmentsPropertyAsync(new ApartmentsPropertyParams { Query = "https://www.apartments.com/141-e-33rd-st-new-york-ny-unit-si-fl16-id43/p6b4mes/" }),
            ["apartments_search"] = () => _client.ApartmentsSearchAsync(new ApartmentsSearchParams { Query = "https://www.apartments.com/new-york-ny/3" }),
            ["apotea_product"] = () => _client.ApoteaProductAsync(new ApoteaProductParams { Query = "https://www.apotea.se/alvedon-filmdragerad-tablett-500-mg-20-st" }),
            ["apotea_search"] = () => _client.ApoteaSearchAsync(new ApoteaSearchParams { Query = "alvedon" }),
            ["argenprop_property"] = () => _client.ArgenpropPropertyAsync(new ArgenpropPropertyParams { Query = "https://www.argenprop.com/departamento-en-venta-en-palermo-chico-5-ambientes--20724993" }),
            ["argenprop_search"] = () => _client.ArgenpropSearchAsync(new ArgenpropSearchParams { Query = "palermo" }),
            ["argos_product"] = () => _client.ArgosProductAsync(new ArgosProductParams { Query = "test" }),
            ["argos_search"] = () => _client.ArgosSearchAsync(new ArgosSearchParams { Query = "laptop" }),
            ["arstechnica_article"] = () => _client.ArstechnicaArticleAsync(new ArstechnicaArticleParams { Query = "https://arstechnica.com/gaming/2026/12/steams-canceled-next-fest-leaves-indie-developers-scrambling-to-survive/" }),
            ["arstechnica_search"] = () => _client.ArstechnicaSearchAsync(new ArstechnicaSearchParams()),
            ["arxiv_paper"] = () => _client.ArxivPaperAsync(new ArxivPaperParams { Query = "2201.00978 or https://arxiv.org/abs/cond-mat/0011267v1." }),
            ["arxiv_search"] = () => _client.ArxivSearchAsync(new ArxivSearchParams { Query = "electron. A paper URL such as https://arxiv.org/abs/2201.00978 returns 400." }),
            ["asahi_article"] = () => _client.AsahiArticleAsync(new AsahiArticleParams { Query = "https://www.asahi.com/articles/ASVD64FKXVD6UTFL00PM.html" }),
            ["asahi_search"] = () => _client.AsahiSearchAsync(new AsahiSearchParams()),
            ["asos_product"] = () => _client.AsosProductAsync(new AsosProductParams { Query = "test" }),
            ["asos_search"] = () => _client.AsosSearchAsync(new AsosSearchParams { Query = "test" }),
            ["auchan_product"] = () => _client.AuchanProductAsync(new AuchanProductParams { Query = "https://www.auchan.fr/charles-alice-specialite-pommes-mangues-sans-sucres-ajoutes/pr-C1177497" }),
            ["auchan_search"] = () => _client.AuchanSearchAsync(new AuchanSearchParams { Query = "pomme" }),
            ["autoblog_article"] = () => _client.AutoblogArticleAsync(new AutoblogArticleParams { Query = "https://www.autoblog.com/news/nissans-private-car-collection-is-a-time-capsule-of-its-american-history" }),
            ["autoblog_search"] = () => _client.AutoblogSearchAsync(new AutoblogSearchParams()),
            ["autodoc_product"] = () => _client.AutodocProductAsync(new AutodocProductParams { Query = "https://www.auto-doc.fr/ridex/7999541" }),
            ["autodoc_product_related"] = () => _client.AutodocProductRelatedAsync(new AutodocProductRelatedParams { Query = "https://www.auto-doc.fr/ridex/7999541", MakerId = 93, VehicleType = "test", MakerName = "RENAULT", ProductId = 7999541 }),
            ["autodoc_search"] = () => _client.AutodocSearchAsync(new AutodocSearchParams { Query = "https://www.auto-doc.fr/search?keyword=frein" }),
            ["autoeurope_result"] = () => _client.AutoeuropeResultAsync(new AutoeuropeResultParams { OfferId = "3CD30DE2D9BE4CE8FC28E20D2702FCC7", Pickup = "CDG", PickupDate = "2026-11-06", DropoffDate = "2026-11-09" }),
            ["autoeurope_search"] = () => _client.AutoeuropeSearchAsync(new AutoeuropeSearchParams { Pickup = "CDG", PickupDate = "2026-11-06", DropoffDate = "2026-11-09" }),
            ["autoscout24_ad"] = () => _client.Autoscout24AdAsync(new Autoscout24AdParams { Query = "https://www.autoscout24.fr/offres/porsche-macan-s-diesel-pano-1-hand-diesel-or-cat_ma57mo20311-547632b2-e4fc-47f3-8143-1a2d7b276366" }),
            ["autoscout24_search"] = () => _client.Autoscout24SearchAsync(new Autoscout24SearchParams { Query = "https://www.autoscout24.fr/lst/volkswagen/golf?atype=C" }),
            ["autotrader_ad"] = () => _client.AutotraderAdAsync(new AutotraderAdParams { Query = "https://www.autotrader.co.uk/car-details/202606053030491" }),
            ["autotrader_search"] = () => _client.AutotraderSearchAsync(new AutotraderSearchParams { Query = "https://www.autotrader.co.uk/car-search?channel=cars&postcode=W1F%208EB&price_search_type=total&sort=relevance&page=1" }),
            ["bbc_article"] = () => _client.BbcArticleAsync(new BbcArticleParams { Query = "https://www.bbc.com/news/articles/cmkgk17zkgqeo" }),
            ["bbc_search"] = () => _client.BbcSearchAsync(new BbcSearchParams()),
            ["bellingcat_article"] = () => _client.BellingcatArticleAsync(new BellingcatArticleParams { Query = "https://www.bellingcat.com/news/2026/12/05/beyond-nitazenes-a-new-generation-of-deadly-synthetic-opioids-emerges/" }),
            ["bellingcat_search"] = () => _client.BellingcatSearchAsync(new BellingcatSearchParams()),
            ["benzinga_article"] = () => _client.BenzingaArticleAsync(new BenzingaArticleParams { Query = "https://www.benzinga.com" }),
            ["benzinga_search"] = () => _client.BenzingaSearchAsync(new BenzingaSearchParams()),
            ["bestbuy_product"] = () => _client.BestbuyProductAsync(new BestbuyProductParams { Query = "https://www.bestbuy.com/product/gigabyte-aero-x16-copilot-pc-165hz-wqxga-rtx-5070-ryzen-ai-7-350-1tb-ssd-16gb-ddr5-windows-11-lunar-white/J3GWPQC2RQ" }),
            ["bestbuy_product_reviews"] = () => _client.BestbuyProductReviewsAsync(new BestbuyProductReviewsParams { Query = "test" }),
            ["bestbuy_search"] = () => _client.BestbuySearchAsync(new BestbuySearchParams { Query = "machine" }),
            ["betalist_search"] = () => _client.BetalistSearchAsync(new BetalistSearchParams { Query = "ai" }),
            ["betalist_startup"] = () => _client.BetalistStartupAsync(new BetalistStartupParams { Query = "batchdata" }),
            ["bfmtv_article"] = () => _client.BfmtvArticleAsync(new BfmtvArticleParams { Query = "https://www.bfmtv.com/economie/economie-social/david-lisnard-voudrait-il-privatiser-la-secu-il-faut-fouiller-dans-son-site-de-campagne-pour-decouvrir-ce-qu-il-veut-faire-s-inspirer-du-modele-neerlandais_AV-202612040106.html" }),
            ["bfmtv_search"] = () => _client.BfmtvSearchAsync(new BfmtvSearchParams()),
            ["bhphotovideo_product"] = () => _client.BhphotovideoProductAsync(new BhphotovideoProductParams { Query = "1948568-REG" }),
            ["bhphotovideo_search"] = () => _client.BhphotovideoSearchAsync(new BhphotovideoSearchParams { Query = "sandisk extreme pro" }),
            ["bigmat_product"] = () => _client.BigmatProductAsync(new BigmatProductParams { Query = "test" }),
            ["bigmat_search"] = () => _client.BigmatSearchAsync(new BigmatSearchParams { Query = "ciment" }),
            ["bild_article"] = () => _client.BildArticleAsync(new BildArticleParams { Query = "https://www.bild.de/ratgeber/gesundheit/kinder/bild-kindergesundheitsgipfel-83891608.bild.html" }),
            ["bild_search"] = () => _client.BildSearchAsync(new BildSearchParams()),
            ["billboard_article"] = () => _client.BillboardArticleAsync(new BillboardArticleParams { Query = "https://www.billboard.com/music/chart-beat/grand-theft-auto-iv-album-second-week-atop-billboard-200-1236396437/" }),
            ["billboard_search"] = () => _client.BillboardSearchAsync(new BillboardSearchParams()),
            ["bing_search"] = () => _client.BingSearchAsync(new BingSearchParams { Query = "artificial intelligence news 2024" }),
            ["biopharmadive_article"] = () => _client.BiopharmadiveArticleAsync(new BiopharmadiveArticleParams { Query = "https://www.biopharmadive.com/news/biotech-charts-fda-leadership-changes-pd1-vegf-stocks/876410/" }),
            ["biopharmadive_search"] = () => _client.BiopharmadiveSearchAsync(new BiopharmadiveSearchParams()),
            ["bitiba_product"] = () => _client.BitibaProductAsync(new BitibaProductParams { Query = "75036. A search link returns 400." }),
            ["bitiba_search"] = () => _client.BitibaSearchAsync(new BitibaSearchParams { Query = "test" }),
            ["bland_ad"] = () => _client.BlandAdAsync(new BlandAdParams { Query = "https://www.bland.is/til-solu/raftaeki/simar-og-fylgihlutir/iphone-17/5307471/" }),
            ["bland_search"] = () => _client.BlandSearchAsync(new BlandSearchParams { Query = "iphone" }),
            ["bleacherreport_article"] = () => _client.BleacherreportArticleAsync(new BleacherreportArticleParams { Query = "https://bleacherreport.com/articles/25541172-2026-nfl-week-13-biggest-takeaways-every-team" }),
            ["bleacherreport_search"] = () => _client.BleacherreportSearchAsync(new BleacherreportSearchParams()),
            ["bleepingcomputer_article"] = () => _client.BleepingcomputerArticleAsync(new BleepingcomputerArticleParams { Query = "https://www.bleepingcomputer.com/news/security/fbi-urges-automated-defenses-against-ai-powered-cyberattacks/" }),
            ["bleepingcomputer_search"] = () => _client.BleepingcomputerSearchAsync(new BleepingcomputerSearchParams()),
            ["blocket_ad"] = () => _client.BlocketAdAsync(new BlocketAdParams { Query = "https://www.blocket.se/recommerce/forsale/item/28139555" }),
            ["blocket_search"] = () => _client.BlocketSearchAsync(new BlocketSearchParams { Query = "cykel" }),
            ["bol_product"] = () => _client.BolProductAsync(new BolProductParams { Query = "9300000240171676" }),
            ["bol_search"] = () => _client.BolSearchAsync(new BolSearchParams { Query = "lego" }),
            ["booking_attraction_info"] = () => _client.BookingAttractionInfoAsync(new BookingAttractionInfoParams { Query = "https://www.booking.com/attractions/fr/pre4ksvwxdrd-seine-river-sightseeing-cruise.fr.html" }),
            ["booking_attraction_search"] = () => _client.BookingAttractionSearchAsync(new BookingAttractionSearchParams { Query = "https://www.booking.com/attractions/searchresults/fr/paris.fr.html" }),
            ["booking_car_search"] = () => _client.BookingCarSearchAsync(new BookingCarSearchParams { Query = "Paris" }),
            ["booking_destination_countries"] = () => _client.BookingDestinationCountriesAsync(new BookingDestinationCountriesParams()),
            ["booking_destination_info"] = () => _client.BookingDestinationInfoAsync(new BookingDestinationInfoParams { Query = "https://www.booking.com/city/fr/paris.fr.html" }),
            ["booking_flight_search"] = () => _client.BookingFlightSearchAsync(new BookingFlightSearchParams { Query = "PAR-LON" }),
            ["booking_hotel_info"] = () => _client.BookingHotelInfoAsync(new BookingHotelInfoParams { Query = "https://www.booking.com/hotel/fr/elysee-montmartre.fr.html" }),
            ["booking_hotel_reviews"] = () => _client.BookingHotelReviewsAsync(new BookingHotelReviewsParams { Query = "https://www.booking.com/hotel/fr/elysee-montmartre.fr.html" }),
            ["booking_hotel_search"] = () => _client.BookingHotelSearchAsync(new BookingHotelSearchParams { Query = "Paris" }),
            ["booking_location_search"] = () => _client.BookingLocationSearchAsync(new BookingLocationSearchParams { Query = "Paris" }),
            ["boulanger_product"] = () => _client.BoulangerProductAsync(new BoulangerProductParams { Query = "https://www.boulanger.com/ref/1193303" }),
            ["boulanger_search"] = () => _client.BoulangerSearchAsync(new BoulangerSearchParams { Query = "aspirateur" }),
            ["boursier_article"] = () => _client.BoursierArticleAsync(new BoursierArticleParams { Query = "https://www.boursier.com/actions/actualites/news/nvidia-reporte-son-depot-10-q-des-comptes-trimestriels-est-ce-gravissime-999673.html" }),
            ["boursier_search"] = () => _client.BoursierSearchAsync(new BoursierSearchParams()),
            ["boursorama_article"] = () => _client.BoursoramaArticleAsync(new BoursoramaArticleParams { Query = "https://www.boursorama.com/actualite-economique/actualites/budget-le-senat-s-oppose-frontalement-au-gouvernement-sur-le-photovoltaique-84751d19109d7aec7830ef34820cff8f" }),
            ["boursorama_search"] = () => _client.BoursoramaSearchAsync(new BoursoramaSearchParams()),
            ["brave_search"] = () => _client.BraveSearchAsync(new BraveSearchParams { Query = "best programming languages 2024" }),
            ["breakingdefense_article"] = () => _client.BreakingdefenseArticleAsync(new BreakingdefenseArticleParams { Query = "https://breakingdefense.com/2026/12/lockheed-eyes-european-partners-for-low-cost-ground-launched-jassm-cruise-missile-exec/" }),
            ["breakingdefense_search"] = () => _client.BreakingdefenseSearchAsync(new BreakingdefenseSearchParams()),
            ["bricklink_product"] = () => _client.BricklinkProductAsync(new BricklinkProductParams { Query = "test" }),
            ["bricklink_search"] = () => _client.BricklinkSearchAsync(new BricklinkSearchParams { Query = "test" }),
            ["brickwatch_search"] = () => _client.BrickwatchSearchAsync(new BrickwatchSearchParams { Query = "test" }),
            ["brickwatch_set"] = () => _client.BrickwatchSetAsync(new BrickwatchSetParams { Query = "test" }),
            ["bricodepot_product"] = () => _client.BricodepotProductAsync(new BricodepotProductParams { Query = "https://www.bricodepot.fr/p/3373270014082/compresseur-coaxial-50l-vertical-10-bars-accessoires-1" }),
            ["bricodepot_search"] = () => _client.BricodepotSearchAsync(new BricodepotSearchParams { Query = "https://www.bricodepot.fr/produits/outillage/outillage-electroportatif-a-main-et-accessoire/perceuse-visseuse-et-outillage-de-percage/perceuse-visseuse-et-perceuse-a-percussion-sans-fil" }),
            ["bricorama_product"] = () => _client.BricoramaProductAsync(new BricoramaProductParams { Query = "https://www.bricorama.fr/p/perceuse-visseuse-sans-fil-18v/3999991691267" }),
            ["bricorama_search"] = () => _client.BricoramaSearchAsync(new BricoramaSearchParams { Query = "perceuse" }),
            ["businessinsider_article"] = () => _client.BusinessinsiderArticleAsync(new BusinessinsiderArticleParams { Query = "https://www.businessinsider.com/career-coaches-millennials-job-market-anxiety-quitting-2026-12" }),
            ["businessinsider_search"] = () => _client.BusinessinsiderSearchAsync(new BusinessinsiderSearchParams()),
            ["canarymedia_article"] = () => _client.CanarymediaArticleAsync(new CanarymediaArticleParams { Query = "https://www.canarymedia.com/articles/solar/2026-year-of-lost-solar-north-carolina" }),
            ["canarymedia_search"] = () => _client.CanarymediaSearchAsync(new CanarymediaSearchParams()),
            ["capital_article"] = () => _client.CapitalArticleAsync(new CapitalArticleParams { Query = "https://www.capital.fr/votre-retraite/pension-revalorisee-en-2027-les-pensions-des-retraites-seront-indexees-assure-jean-philippe-tanguy-1532452" }),
            ["capital_search"] = () => _client.CapitalSearchAsync(new CapitalSearchParams()),
            ["capterra_reviews"] = () => _client.CapterraReviewsAsync(new CapterraReviewsParams { Query = "test" }),
            ["capterra_search"] = () => _client.CapterraSearchAsync(new CapterraSearchParams { Query = "project-management-software" }),
            ["carnival_search"] = () => _client.CarnivalSearchAsync(new CarnivalSearchParams()),
            ["carrefour_product"] = () => _client.CarrefourProductAsync(new CarrefourProductParams { Query = "https://www.carrefour.fr/p/oeufs-de-caille-le-gaulois-3266980075934" }),
            ["carrefour_search"] = () => _client.CarrefourSearchAsync(new CarrefourSearchParams { Query = "pomme" }),
            ["carrefour_suggest"] = () => _client.CarrefourSuggestAsync(new CarrefourSuggestParams { Query = "coca" }),
            ["castorama_product"] = () => _client.CastoramaProductAsync(new CastoramaProductParams { Query = "https://www.castorama.fr/mastic-bain-et-cuisine-rubson-blanc-280ml/5410091628840_CAFR.prd" }),
            ["castorama_search"] = () => _client.CastoramaSearchAsync(new CastoramaSearchParams { Query = "joint-silicone" }),
            ["cbsnews_article"] = () => _client.CbsnewsArticleAsync(new CbsnewsArticleParams { Query = "https://www.cbsnews.com/news/chuck-schumer-retiring-2028-senate-democrats/" }),
            ["cbsnews_search"] = () => _client.CbsnewsSearchAsync(new CbsnewsSearchParams()),
            ["cbssports_article"] = () => _client.CbssportsArticleAsync(new CbssportsArticleParams { Query = "https://www.cbssports.com/betting/news/college-football/" }),
            ["cbssports_search"] = () => _client.CbssportsSearchAsync(new CbssportsSearchParams()),
            ["cdiscount_product"] = () => _client.CdiscountProductAsync(new CdiscountProductParams { Query = "https://www.cdiscount.com/dp.aspx?sku=geb3283981070560" }),
            ["cdiscount_product_offer"] = () => _client.CdiscountProductOfferAsync(new CdiscountProductOfferParams { Query = "https://www.cdiscount.com/mp-352880-auc3283981039048.html" }),
            ["cdiscount_search"] = () => _client.CdiscountSearchAsync(new CdiscountSearchParams { Query = "https://www.cdiscount.com/search/10/laptop.html" }),
            ["celebritycruises_search"] = () => _client.CelebritycruisesSearchAsync(new CelebritycruisesSearchParams { Query = "https://www.celebritycruises.com/cruises" }),
            ["centris_property"] = () => _client.CentrisPropertyAsync(new CentrisPropertyParams { Query = "https://www.centris.ca/en/condos~for-sale~montreal-le-sud-ouest/17796540" }),
            ["centris_search"] = () => _client.CentrisSearchAsync(new CentrisSearchParams { Query = "montreal" }),
            ["cfnewsimmo_article"] = () => _client.CfnewsimmoArticleAsync(new CfnewsimmoArticleParams { Query = "https://www.cfnewsimmo.net/L-actualite/Transactions/Panattoni-deploie-ses-capitaux-en-Alsace-509791" }),
            ["cfnewsimmo_search"] = () => _client.CfnewsimmoSearchAsync(new CfnewsimmoSearchParams()),
            ["cfodive_article"] = () => _client.CfodiveArticleAsync(new CfodiveArticleParams { Query = "https://www.cfodive.com/news/us-employers-unexpectedly-shed-6000-jobs-last-month-hiring-slowed/876496/" }),
            ["cfodive_search"] = () => _client.CfodiveSearchAsync(new CfodiveSearchParams()),
            ["challenges_article"] = () => _client.ChallengesArticleAsync(new ChallengesArticleParams { Query = "https://www.challenges.fr/economie/exclusif-les-grands-patrons-parlent-moins-mais-on-parle-toujours-deux-decouvrez-le-classement-challenges-des-patrons-les-plus-influents-de-france_647160" }),
            ["challenges_search"] = () => _client.ChallengesSearchAsync(new ChallengesSearchParams()),
            ["chewy_product"] = () => _client.ChewyProductAsync(new ChewyProductParams { Query = "test" }),
            ["chewy_search"] = () => _client.ChewySearchAsync(new ChewySearchParams { Query = "test" }),
            ["chrono24_product"] = () => _client.Chrono24ProductAsync(new Chrono24ProductParams { Query = "test" }),
            ["chrono24_search"] = () => _client.Chrono24SearchAsync(new Chrono24SearchParams()),
            ["clarin_article"] = () => _client.ClarinArticleAsync(new ClarinArticleParams { Query = "https://www.clarin.com/deportes/f1-gp-abu-dhabi-colapinto-vivo-hora-carrera-grilla-largada-ver-formula-1_0_If5ryCEiN4.html" }),
            ["clarin_search"] = () => _client.ClarinSearchAsync(new ClarinSearchParams()),
            ["clearedjobs_job"] = () => _client.ClearedjobsJobAsync(new ClearedjobsJobParams { Query = "analyst-washington-district-of-columbia-1902823." }),
            ["clearedjobs_search"] = () => _client.ClearedjobsSearchAsync(new ClearedjobsSearchParams { Query = "analyst. A job URL returns 400." }),
            ["climatehome_article"] = () => _client.ClimatehomeArticleAsync(new ClimatehomeArticleParams { Query = "https://www.climatechangenews.com/2026/12/04/ipcc-agrees-2027-budget-but-leaves-key-meetings-hostage-to-report-timeline-row/" }),
            ["climatehome_search"] = () => _client.ClimatehomeSearchAsync(new ClimatehomeSearchParams()),
            ["cna_article"] = () => _client.CnaArticleAsync(new CnaArticleParams { Query = "https://www.channelnewsasia.com/singapore/jetstar-airways-budget-airlines-singapore-travellers-6607741" }),
            ["cna_search"] = () => _client.CnaSearchAsync(new CnaSearchParams()),
            ["cnbc_article"] = () => _client.CnbcArticleAsync(new CnbcArticleParams { Query = "https://www.cnbc.com/2026/12/03/stock-market-today-live-updates.html" }),
            ["cnbc_search"] = () => _client.CnbcSearchAsync(new CnbcSearchParams()),
            ["cnn_article"] = () => _client.CnnArticleAsync(new CnnArticleParams { Query = "https://www.cnn.com/2026/12/06/politics/live-news/chuck-schumer-senate-democrats" }),
            ["cnn_search"] = () => _client.CnnSearchAsync(new CnnSearchParams()),
            ["cointelegraph_article"] = () => _client.CointelegraphArticleAsync(new CointelegraphArticleParams { Query = "https://cointelegraph.com/news/nsa-mulls-restrictions-on-ai-powered-cryptography-research-reuters" }),
            ["cointelegraph_search"] = () => _client.CointelegraphSearchAsync(new CointelegraphSearchParams()),
            ["company"] = () => _client.CompanyAsync(new CompanyParams { Query = "gucci.com" }),
            ["coolblue_product"] = () => _client.CoolblueProductAsync(new CoolblueProductParams { Query = "https://www.coolblue.be/nl/product/905648/sony-wh-1000xm5-zwart.html" }),
            ["coolblue_search"] = () => _client.CoolblueSearchAsync(new CoolblueSearchParams { Query = "sony wh-1000xm5" }),
            ["coolshop_product"] = () => _client.CoolshopProductAsync(new CoolshopProductParams { Query = "https://www.coolshop.is/vara/lego-lego-iconic-festive-gingerbread-house-40809/23T87K/" }),
            ["coolshop_search"] = () => _client.CoolshopSearchAsync(new CoolshopSearchParams { Query = "lego" }),
            ["copart_lot"] = () => _client.CopartLotAsync(new CopartLotParams { Query = "55295666" }),
            ["copart_search"] = () => _client.CopartSearchAsync(new CopartSearchParams { Query = "chevrolet" }),
            ["corriere_article"] = () => _client.CorriereArticleAsync(new CorriereArticleParams { Query = "https://www.corriere.it/elezioni/2027/politiche/sondaggi/26_novembre_28/sondaggio-pagnoncelli-fdi-scende-eb69044b-e303-4b71-a414-05cd0f36exlk.shtml" }),
            ["corriere_search"] = () => _client.CorriereSearchAsync(new CorriereSearchParams()),
            ["costacrociere_search"] = () => _client.CostacrociereSearchAsync(new CostacrociereSearchParams()),
            ["costco_product"] = () => _client.CostcoProductAsync(new CostcoProductParams { Query = "4000266385" }),
            ["costco_search"] = () => _client.CostcoSearchAsync(new CostcoSearchParams { Query = "home" }),
            ["courthousenews_article"] = () => _client.CourthousenewsArticleAsync(new CourthousenewsArticleParams { Query = "https://www.courthousenews.com/supreme-court-wont-block-firing-squad-execution-of-fort-hood-shooter/" }),
            ["courthousenews_search"] = () => _client.CourthousenewsSearchAsync(new CourthousenewsSearchParams()),
            ["craigslist_ad"] = () => _client.CraigslistAdAsync(new CraigslistAdParams { Query = "https://www.craigslist.org/view/d/brooklyn-columbia-mens-rapid-rivers/4PqnjGuq6faA85haaiLjDt" }),
            ["craigslist_search"] = () => _client.CraigslistSearchAsync(new CraigslistSearchParams { Query = "bicycle" }),
            ["crunchbase_company_info"] = () => _client.CrunchbaseCompanyInfoAsync(new CrunchbaseCompanyInfoParams()),
            ["crunchbase_event"] = () => _client.CrunchbaseEventAsync(new CrunchbaseEventParams { Query = "london-tech-week-2025" }),
            ["crunchbase_funding_round"] = () => _client.CrunchbaseFundingRoundAsync(new CrunchbaseFundingRoundParams { Query = "openai-secondary-market--3bab6e98" }),
            ["crunchbase_funding_rounds"] = () => _client.CrunchbaseFundingRoundsAsync(new CrunchbaseFundingRoundsParams()),
            ["crunchbase_people_info"] = () => _client.CrunchbasePeopleInfoAsync(new CrunchbasePeopleInfoParams { Query = "alex-martin" }),
            ["crunchbase_search"] = () => _client.CrunchbaseSearchAsync(new CrunchbaseSearchParams { Query = "openai" }),
            ["cultura_product"] = () => _client.CulturaProductAsync(new CulturaProductParams { Query = "https://www.cultura.com/p-harry-potter-et-le-prisonnier-d-azkaban-illustre-par-minalima-9782075193993.html" }),
            ["cultura_search"] = () => _client.CulturaSearchAsync(new CulturaSearchParams { Query = "harry potter" }),
            ["cyberscoop_article"] = () => _client.CyberscoopArticleAsync(new CyberscoopArticleParams { Query = "https://cyberscoop.com/anthropic-openai-cryptography-weaknesses-post-quantum-migration/" }),
            ["cyberscoop_search"] = () => _client.CyberscoopSearchAsync(new CyberscoopSearchParams()),
            ["cybersecuritydive_article"] = () => _client.CybersecuritydiveArticleAsync(new CybersecuritydiveArticleParams { Query = "https://www.cybersecuritydive.com/news/doordash-november-cyberattack-automated-ai-tools/876429/" }),
            ["cybersecuritydive_search"] = () => _client.CybersecuritydiveSearchAsync(new CybersecuritydiveSearchParams()),
            ["daft_property"] = () => _client.DaftPropertyAsync(new DaftPropertyParams { Query = "test" }),
            ["daft_search"] = () => _client.DaftSearchAsync(new DaftSearchParams { Query = "dublin" }),
            ["dailydev_post"] = () => _client.DailydevPostAsync(new DailydevPostParams { Query = "https://daily.dev/posts/it-s-not-just-you-next-js-is-getting-harder-to-use-g9eaukjmn" }),
            ["dailydev_search"] = () => _client.DailydevSearchAsync(new DailydevSearchParams { Query = "react" }),
            ["dailymaverick_article"] = () => _client.DailymaverickArticleAsync(new DailymaverickArticleParams { Query = "https://www.dailymaverick.co.za/article/2026-12-05-geordin-hill-lewis-holds-the-key-to-south-africas-data-centre-future/" }),
            ["dailymaverick_search"] = () => _client.DailymaverickSearchAsync(new DailymaverickSearchParams()),
            ["darkreading_article"] = () => _client.DarkreadingArticleAsync(new DarkreadingArticleParams { Query = "https://www.darkreading.com/cyber-risk/security-skeptic-guide-frontier-model-speculation" }),
            ["darkreading_search"] = () => _client.DarkreadingSearchAsync(new DarkreadingSearchParams()),
            ["darty_product"] = () => _client.DartyProductAsync(new DartyProductParams { Query = "https://www.darty.com/nav/achat/petit_electromenager/aspirateur-balai_main/aspirateur_balai/dyson_piston_animal.html" }),
            ["darty_search"] = () => _client.DartySearchAsync(new DartySearchParams { Query = "aspirateur" }),
            ["datasets_linkedin_company"] = () => _client.DatasetsLinkedinCompanyAsync(new DatasetsLinkedinCompanyParams()),
            ["dba_ad"] = () => _client.DbaAdAsync(new DbaAdParams { Query = "https://www.dba.dk/recommerce/forsale/item/26892479" }),
            ["dba_search"] = () => _client.DbaSearchAsync(new DbaSearchParams { Query = "cykel" }),
            ["deadline_article"] = () => _client.DeadlineArticleAsync(new DeadlineArticleParams { Query = "https://deadline.com/2026/12/box-office-violent-night-2-hunger-games-1237240635/" }),
            ["deadline_search"] = () => _client.DeadlineSearchAsync(new DeadlineSearchParams()),
            ["dealseek_deal"] = () => _client.DealseekDealAsync(new DealseekDealParams { Query = "https://dealseek.com/dp/B0GWFGPMQ4" }),
            ["dealseek_search"] = () => _client.DealseekSearchAsync(new DealseekSearchParams { Query = "laptop" }),
            ["decathlon_product"] = () => _client.DecathlonProductAsync(new DecathlonProductParams { Query = "https://www.decathlon.fr/p/gourde-alu-1l-avec-bouchon-instantane-composee-a-100percent-dalu-recycle-bleu/330041/c98m8612536" }),
            ["decathlon_search"] = () => _client.DecathlonSearchAsync(new DecathlonSearchParams { Query = "gourde" }),
            ["decrypt_article"] = () => _client.DecryptArticleAsync(new DecryptArticleParams { Query = "https://decrypt.co/news/artificial-intelligence" }),
            ["decrypt_search"] = () => _client.DecryptSearchAsync(new DecryptSearchParams()),
            ["defensenews_article"] = () => _client.DefensenewsArticleAsync(new DefensenewsArticleParams { Query = "https://www.defensenews.com/news/pentagon-congress/2026/11/30/majority-of-listings-in-tricare-provider-directories-are-inaccurate-watchdog-finds/" }),
            ["defensenews_search"] = () => _client.DefensenewsSearchAsync(new DefensenewsSearchParams()),
            ["democracynow_article"] = () => _client.DemocracynowArticleAsync(new DemocracynowArticleParams { Query = "https://www.democracynow.org/2026/12/4/nvidia_huang" }),
            ["democracynow_search"] = () => _client.DemocracynowSearchAsync(new DemocracynowSearchParams()),
            ["depop_product"] = () => _client.DepopProductAsync(new DepopProductParams { Query = "test" }),
            ["depop_search"] = () => _client.DepopSearchAsync(new DepopSearchParams { Query = "test" }),
            ["despegar_ad"] = () => _client.DespegarAdAsync(new DespegarAdParams { Query = "test" }),
            ["despegar_flight_search"] = () => _client.DespegarFlightSearchAsync(new DespegarFlightSearchParams { Query = "BUE-MAD" }),
            ["despegar_hotel_rooms"] = () => _client.DespegarHotelRoomsAsync(new DespegarHotelRoomsParams { Query = "https://www.despegar.com.ar/accommodations/detail/1612020/2026-12-15/2026-12-16/2" }),
            ["despegar_location_search"] = () => _client.DespegarLocationSearchAsync(new DespegarLocationSearchParams { Query = "Buenos Aires" }),
            ["despegar_search"] = () => _client.DespegarSearchAsync(new DespegarSearchParams { Query = "Buenos Aires" }),
            ["devhunt_product"] = () => _client.DevhuntProductAsync(new DevhuntProductParams { Query = "spring-prompt" }),
            ["devhunt_search"] = () => _client.DevhuntSearchAsync(new DevhuntSearchParams { Query = "https://devhunt.org/tools/ai" }),
            ["digikey_product"] = () => _client.DigikeyProductAsync(new DigikeyProductParams { Query = "https://www.digikey.fr/fr/products/detail/phoenix-contact/2981965/3604293" }),
            ["digikey_search"] = () => _client.DigikeySearchAsync(new DigikeySearchParams { Query = "phoenix contact" }),
            ["dior_product"] = () => _client.DiorProductAsync(new DiorProductParams { Query = "test" }),
            ["doaj_article"] = () => _client.DoajArticleAsync(new DoajArticleParams { Query = "000004687a3a411cb466625281f2ceb0." }),
            ["doaj_journal"] = () => _client.DoajJournalAsync(new DoajJournalParams { Query = "2747-173X." }),
            ["doaj_search"] = () => _client.DoajSearchAsync(new DoajSearchParams { Query = "climate. An article or journal URL returns 400." }),
            ["domain_dnsbl"] = () => _client.DomainDnsblAsync(new DomainDnsblParams { Query = "185.122.10.10" }),
            ["domain_malicious"] = () => _client.DomainMaliciousAsync(new DomainMaliciousParams { Query = "197.33.189.70" }),
            ["domain_whois"] = () => _client.DomainWhoisAsync(new DomainWhoisParams { Query = "piloterr.com" }),
            ["domaincomau_property"] = () => _client.DomaincomauPropertyAsync(new DomaincomauPropertyParams { Query = "https://www.domain.com.au/7d-27-31-ocean-street-n-bondi-nsw-2026-2021178032" }),
            ["domaincomau_search"] = () => _client.DomaincomauSearchAsync(new DomaincomauSearchParams { Query = "Bondi NSW 2026" }),
            ["donedeal_ad"] = () => _client.DonedealAdAsync(new DonedealAdParams { Query = "https://www.donedeal.ie/phones-for-sale/iphone-15-pink/43495555" }),
            ["donedeal_search"] = () => _client.DonedealSearchAsync(new DonedealSearchParams { Query = "iphone" }),
            ["duckduckgo_search"] = () => _client.DuckduckgoSearchAsync(new DuckduckgoSearchParams { Query = "test" }),
            ["e360_article"] = () => _client.E360ArticleAsync(new E360ArticleParams { Query = "https://e360.yale.edu/features/2026-midterm-elections-states-environment" }),
            ["e360_search"] = () => _client.E360SearchAsync(new E360SearchParams()),
            ["ebay_product"] = () => _client.EbayProductAsync(new EbayProductParams { Query = "257758922911" }),
            ["ebay_search"] = () => _client.EbaySearchAsync(new EbaySearchParams { Query = "laptop" }),
            ["elcorteingles_product"] = () => _client.ElcorteinglesProductAsync(new ElcorteinglesProductParams { Query = "A200910175" }),
            ["elcorteingles_search"] = () => _client.ElcorteinglesSearchAsync(new ElcorteinglesSearchParams { Query = "marino" }),
            ["eleclerc_product"] = () => _client.EleclercProductAsync(new EleclercProductParams { Query = "3564700201442" }),
            ["eleclerc_search"] = () => _client.EleclercSearchAsync(new EleclercSearchParams { Query = "pomme" }),
            ["eleclerc_suggest"] = () => _client.EleclercSuggestAsync(new EleclercSuggestParams { Query = "pomme" }),
            ["electrek_article"] = () => _client.ElectrekArticleAsync(new ElectrekArticleParams { Query = "https://electrek.co/2026/12/04/tesla-china-partial-approval-assisted-driving-vs-fsd/" }),
            ["electrek_search"] = () => _client.ElectrekSearchAsync(new ElectrekSearchParams()),
            ["elkjop_product"] = () => _client.ElkjopProductAsync(new ElkjopProductParams { Query = "https://www.elgiganten.dk/product/mobil-tablet-smartwatch/mobiltelefon/samsung-galaxy-a57-5g-smartphone-8128gb-marinebla/1059805" }),
            ["elkjop_search"] = () => _client.ElkjopSearchAsync(new ElkjopSearchParams { Query = "hovedtelefoner" }),
            ["elko_product"] = () => _client.ElkoProductAsync(new ElkoProductParams { Query = "https://elko.is/vorur/apple-airpods-pro-3-406385/MFHP4ZMA" }),
            ["elko_search"] = () => _client.ElkoSearchAsync(new ElkoSearchParams { Query = "iphone" }),
            ["elmundo_article"] = () => _client.ElmundoArticleAsync(new ElmundoArticleParams { Query = "https://www.elmundo.es/espana/2026/12/06/6b1562b5fc6c8323778b4577.html" }),
            ["elmundo_search"] = () => _client.ElmundoSearchAsync(new ElmundoSearchParams()),
            ["elpais_article"] = () => _client.ElpaisArticleAsync(new ElpaisArticleParams { Query = "https://elpais.com/espana/2026-12-06/feijoo-una-coalicion-bien-acordada-da-estabilidad-a-la-nacion.html" }),
            ["elpais_search"] = () => _client.ElpaisSearchAsync(new ElpaisSearchParams()),
            ["email_analyzes"] = () => _client.EmailAnalyzesAsync(new EmailAnalyzesParams { Query = "airbus.com" }),
            ["email_finder"] = () => _client.EmailFinderAsync(new EmailFinderParams { Query = "Jane Doe" }),
            ["email_verify"] = () => _client.EmailVerifyAsync(new EmailVerifyParams { Query = "jane.doe@example.com" }),
            ["endclothing_product"] = () => _client.EndclothingProductAsync(new EndclothingProductParams { Query = "test" }),
            ["endclothing_search"] = () => _client.EndclothingSearchAsync(new EndclothingSearchParams { Query = "test" }),
            ["endpoints_article"] = () => _client.EndpointsArticleAsync(new EndpointsArticleParams { Query = "https://endpoints.news/topic-hub/ai-drug-discovery-news-analysis-and-interviews/" }),
            ["endpoints_search"] = () => _client.EndpointsSearchAsync(new EndpointsSearchParams()),
            ["epicgames_product"] = () => _client.EpicgamesProductAsync(new EpicgamesProductParams { Query = "test" }),
            ["epicgames_search"] = () => _client.EpicgamesSearchAsync(new EpicgamesSearchParams { Query = "test" }),
            ["etsy_listing"] = () => _client.EtsyListingAsync(new EtsyListingParams { Query = "https://www.etsy.com/listing/4325622429/handmade-ceramic-mug-natural-white" }),
            ["etsy_search"] = () => _client.EtsySearchAsync(new EtsySearchParams { Query = "ceramic mug" }),
            ["eurogamer_article"] = () => _client.EurogamerArticleAsync(new EurogamerArticleParams { Query = "https://www.eurogamer.net/upcoming-video-games-2026-releases" }),
            ["eurogamer_search"] = () => _client.EurogamerSearchAsync(new EurogamerSearchParams()),
            ["euronews_article"] = () => _client.EuronewsArticleAsync(new EuronewsArticleParams { Query = "https://www.euronews.com/2026/12/06/poland-intercepts-russian-il-20-reconnaissance-plane-over-baltic-sea" }),
            ["euronews_search"] = () => _client.EuronewsSearchAsync(new EuronewsSearchParams()),
            ["europages_company"] = () => _client.EuropagesCompanyAsync(new EuropagesCompanyParams { Query = "https://www.europages.fr/fr/company/synyco-sas-22106635" }),
            ["europages_search"] = () => _client.EuropagesSearchAsync(new EuropagesSearchParams { Query = "emballage" }),
            ["eventbrite_event"] = () => _client.EventbriteEventAsync(new EventbriteEventParams { Query = "2002625586037" }),
            ["eventbrite_search"] = () => _client.EventbriteSearchAsync(new EventbriteSearchParams()),
            ["expedia_ad"] = () => _client.ExpediaAdAsync(new ExpediaAdParams { Query = "https://www.expedia.com/New-York-Hotels-Hilton-New-York-Fashion-District.h3117215.Hotel-Information" }),
            ["expedia_flight"] = () => _client.ExpediaFlightAsync(new ExpediaFlightParams { Query = "JFK-LAX" }),
            ["expedia_search"] = () => _client.ExpediaSearchAsync(new ExpediaSearchParams { Query = "https://euro.expedia.net/Hotel-Search?currency=EUR&siteid=4400&destination=Toulouse" }),
            ["fashionphile_product"] = () => _client.FashionphileProductAsync(new FashionphileProductParams { Query = "celine-supple-shiny-lambskin-little-new-luggage-black-1978804" }),
            ["fashionphile_search"] = () => _client.FashionphileSearchAsync(new FashionphileSearchParams { Query = "celine" }),
            ["fastcompany_article"] = () => _client.FastcompanyArticleAsync(new FastcompanyArticleParams { Query = "https://www.fastcompany.com" }),
            ["fastcompany_search"] = () => _client.FastcompanySearchAsync(new FastcompanySearchParams()),
            ["faz_article"] = () => _client.FazArticleAsync(new FazArticleParams { Query = "https://www.faz.net/aktuell/wirtschaft/mehr-wirtschaft/merz-klingbeil-und-die-reform-jetzt-kommt-die-rente-mit-70-accg-201735130.html" }),
            ["faz_search"] = () => _client.FazSearchAsync(new FazSearchParams()),
            ["fazier_product"] = () => _client.FazierProductAsync(new FazierProductParams { Query = "spumio-clean" }),
            ["fazier_search"] = () => _client.FazierSearchAsync(new FazierSearchParams { Query = "daily" }),
            ["feedback"] = () => _client.FeedbackAsync(new FeedbackParams { Message = "test" }),
            ["fiercepharma_article"] = () => _client.FiercepharmaArticleAsync(new FiercepharmaArticleParams { Query = "https://www.fiercepharma.com" }),
            ["fiercepharma_search"] = () => _client.FiercepharmaSearchAsync(new FiercepharmaSearchParams()),
            ["finder_chewy_products"] = () => _client.FinderChewyProductsAsync(new FinderChewyProductsParams()),
            ["finder_eleclerc_stores"] = () => _client.FinderEleclercStoresAsync(new FinderEleclercStoresParams { Query = "paris" }),
            ["finder_google_countries"] = () => _client.FinderGoogleCountriesAsync(new FinderGoogleCountriesParams { Query = "fr" }),
            ["finder_google_languages"] = () => _client.FinderGoogleLanguagesAsync(new FinderGoogleLanguagesParams { Query = "french" }),
            ["finder_google_locations"] = () => _client.FinderGoogleLocationsAsync(new FinderGoogleLocationsParams { Query = "Paris" }),
            ["finder_leroymerlin_products"] = () => _client.FinderLeroymerlinProductsAsync(new FinderLeroymerlinProductsParams()),
            ["finder_leroymerlin_stores"] = () => _client.FinderLeroymerlinStoresAsync(new FinderLeroymerlinStoresParams { Query = "balma" }),
            ["finder_linkedin_industries"] = () => _client.FinderLinkedinIndustriesAsync(new FinderLinkedinIndustriesParams { Query = "software development" }),
            ["finder_mrbricolage_stores"] = () => _client.FinderMrbricolageStoresAsync(new FinderMrbricolageStoresParams { Query = "matignon" }),
            ["finn_ad"] = () => _client.FinnAdAsync(new FinnAdParams { Query = "https://www.finn.no/recommerce/forsale/item/417198901" }),
            ["finn_search"] = () => _client.FinnSearchAsync(new FinnSearchParams { Query = "sykkel" }),
            ["fiverr_profile_info"] = () => _client.FiverrProfileInfoAsync(new FiverrProfileInfoParams { Query = "https://www.fiverr.com/username" }),
            ["fiverr_search"] = () => _client.FiverrSearchAsync(new FiverrSearchParams { Query = "https://www.fiverr.com/search/gigs?query=website+development" }),
            ["flipkart_product"] = () => _client.FlipkartProductAsync(new FlipkartProductParams { Query = "https://www.flipkart.com/apple-iphone-15-black-128-gb/p/itm6ac6485515ae4" }),
            ["flipkart_search"] = () => _client.FlipkartSearchAsync(new FlipkartSearchParams { Query = "laptop" }),
            ["fnac_product"] = () => _client.FnacProductAsync(new FnacProductParams { Query = "23428278" }),
            ["fnac_search"] = () => _client.FnacSearchAsync(new FnacSearchParams { Query = "iphone" }),
            ["folha_article"] = () => _client.FolhaArticleAsync(new FolhaArticleParams { Query = "https://www1.folha.uol.com.br/blogs/o-mundo-e-uma-bola/2026/12/gremio-e-mirassol-manipulam-resultado-e-ficara-por-isso-mesmo.shtml" }),
            ["folha_search"] = () => _client.FolhaSearchAsync(new FolhaSearchParams()),
            ["forbes_article"] = () => _client.ForbesArticleAsync(new ForbesArticleParams { Query = "https://www.forbes.com" }),
            ["forbes_search"] = () => _client.ForbesSearchAsync(new ForbesSearchParams()),
            ["foreignpolicy_article"] = () => _client.ForeignpolicyArticleAsync(new ForeignpolicyArticleParams { Query = "https://foreignpolicy.com/2026/11/30/spain-election-right-wing-vox-abascal-feijoo/" }),
            ["foreignpolicy_search"] = () => _client.ForeignpolicySearchAsync(new ForeignpolicySearchParams()),
            ["forever21_product"] = () => _client.Forever21ProductAsync(new Forever21ProductParams { Query = "test" }),
            ["fortune_article"] = () => _client.FortuneArticleAsync(new FortuneArticleParams { Query = "https://fortune.com/2026/12/06/stock-market-today-23-5-trading-nvidia-jensen-huang-intelligence-hearing-fed-rate-hike-fomc-meeting/" }),
            ["fortune_search"] = () => _client.FortuneSearchAsync(new FortuneSearchParams()),
            ["fotocasa_ad"] = () => _client.FotocasaAdAsync(new FotocasaAdParams { Query = "https://www.fotocasa.es/es/comprar/vivienda/madrid-capital/aire-acondicionado-calefaccion-terraza-ascensor-amueblado/190589697/d" }),
            ["fotocasa_search"] = () => _client.FotocasaSearchAsync(new FotocasaSearchParams { Query = "madrid" }),
            ["foxnews_article"] = () => _client.FoxnewsArticleAsync(new FoxnewsArticleParams { Query = "https://www.foxnews.com/us/survivors-witnesses-recount-nidal-hasans-firing-squad-execution-17-years-after-fort-hood-attack" }),
            ["foxnews_search"] = () => _client.FoxnewsSearchAsync(new FoxnewsSearchParams()),
            ["france24_article"] = () => _client.France24ArticleAsync(new France24ArticleParams { Query = "https://www.france24.com/en/live/20261206-middle-east-live-israel-says-it-killed-hamas-military-chief-in-gaza-strike" }),
            ["france24_search"] = () => _client.France24SearchAsync(new France24SearchParams()),
            ["franceinfo_article"] = () => _client.FranceinfoArticleAsync(new FranceinfoArticleParams { Query = "https://www.franceinfo.fr/monde/iran/crise-dans-le-detroit-d-ormuz/" }),
            ["franceinfo_search"] = () => _client.FranceinfoSearchAsync(new FranceinfoSearchParams()),
            ["franchisedirect_franchise"] = () => _client.FranchisedirectFranchiseAsync(new FranchisedirectFranchiseParams { Query = "https://www.franchisedirect.com/coffee-franchises/coffeenow" }),
            ["franchisedirect_search"] = () => _client.FranchisedirectSearchAsync(new FranchisedirectSearchParams { Query = "coffee" }),
            ["freightwaves_article"] = () => _client.FreightwavesArticleAsync(new FreightwavesArticleParams { Query = "https://www.freightwaves.com/news/borderlands-mexico-breaking-the-borders-digital-wall-could-transform-trucking-gateways" }),
            ["freightwaves_search"] = () => _client.FreightwavesSearchAsync(new FreightwavesSearchParams()),
            ["fressnapf_product"] = () => _client.FressnapfProductAsync(new FressnapfProductParams { Query = "https://www.fressnapf.de/p/royal-canin-maxi-adult-15-kg-1003112004/" }),
            ["fressnapf_search"] = () => _client.FressnapfSearchAsync(new FressnapfSearchParams { Query = "halsband" }),
            ["fromjapan_auction"] = () => _client.FromjapanAuctionAsync(new FromjapanAuctionParams { Query = "https://www.fromjapan.co.jp/japan/fr/auction/yahoo/input/x1255375564/" }),
            ["fromjapan_search"] = () => _client.FromjapanSearchAsync(new FromjapanSearchParams { Query = "https://www.fromjapan.co.jp/japan/fr/item/search/dz/Al_11_Yh_RaRmMr_N_N_0A00ja0000_N/" }),
            ["funda_property"] = () => _client.FundaPropertyAsync(new FundaPropertyParams { Query = "https://www.funda.nl/detail/koop/amsterdam/appartement-hillegomstraat-57-1/44654106/" }),
            ["funda_search"] = () => _client.FundaSearchAsync(new FundaSearchParams { Query = "amsterdam" }),
            ["g2_product_info"] = () => _client.G2ProductInfoAsync(new G2ProductInfoParams { Query = "postman" }),
            ["gamekult_article"] = () => _client.GamekultArticleAsync(new GamekultArticleParams { Query = "https://www.gamekult.com/jeux/the-legend-of-zelda-ocarina-of-time-3050889477.html" }),
            ["gamekult_search"] = () => _client.GamekultSearchAsync(new GamekultSearchParams()),
            ["github_user_info"] = () => _client.GithubUserInfoAsync(new GithubUserInfoParams { Query = "https://github.com/example-user" }),
            ["glassdoor_company_info"] = () => _client.GlassdoorCompanyInfoAsync(new GlassdoorCompanyInfoParams { Query = "1692882" }),
            ["glassdoor_company_search"] = () => _client.GlassdoorCompanySearchAsync(new GlassdoorCompanySearchParams { Query = "airbus" }),
            ["glassdoor_job_info"] = () => _client.GlassdoorJobInfoAsync(new GlassdoorJobInfoParams { Query = "1010283388161" }),
            ["glassdoor_job_search"] = () => _client.GlassdoorJobSearchAsync(new GlassdoorJobSearchParams { Query = "security" }),
            ["globeandmail_article"] = () => _client.GlobeandmailArticleAsync(new GlobeandmailArticleParams { Query = "https://www.theglobeandmail.com/world/article-eight-killed-in-attack-on-canadian-operated-mining-project-in-pakistan/" }),
            ["globeandmail_search"] = () => _client.GlobeandmailSearchAsync(new GlobeandmailSearchParams()),
            ["globest_article"] = () => _client.GlobestArticleAsync(new GlobestArticleParams { Query = "https://www.globest.com" }),
            ["globest_search"] = () => _client.GlobestSearchAsync(new GlobestSearchParams()),
            ["goat_prices"] = () => _client.GoatPricesAsync(new GoatPricesParams { Query = "test" }),
            ["goat_product"] = () => _client.GoatProductAsync(new GoatProductParams { Query = "test" }),
            ["goat_search"] = () => _client.GoatSearchAsync(new GoatSearchParams { Query = "jordan" }),
            ["goat_trends"] = () => _client.GoatTrendsAsync(new GoatTrendsParams()),
            ["goodreads_book"] = () => _client.GoodreadsBookAsync(new GoodreadsBookParams { Query = "44767458" }),
            ["goodreads_search"] = () => _client.GoodreadsSearchAsync(new GoodreadsSearchParams { Query = "dune" }),
            ["google_images"] = () => _client.GoogleImagesAsync(new GoogleImagesParams { Query = "mountain landscape" }),
            ["google_jobs"] = () => _client.GoogleJobsAsync(new GoogleJobsParams { Query = "software engineer" }),
            ["google_maps"] = () => _client.GoogleMapsAsync(new GoogleMapsParams { Query = "coffee shop paris" }),
            ["google_news"] = () => _client.GoogleNewsAsync(new GoogleNewsParams { Query = "artificial intelligence news" }),
            ["google_search"] = () => _client.GoogleSearchAsync(new GoogleSearchParams { Query = "best electric cars 2024" }),
            ["google_search_ai"] = () => _client.GoogleSearchAiAsync(new GoogleSearchAiParams { Query = "what is mozilla firefox" }),
            ["google_search_autocomplete"] = () => _client.GoogleSearchAutocompleteAsync(new GoogleSearchAutocompleteParams { Query = "coffee" }),
            ["google_shopping"] = () => _client.GoogleShoppingAsync(new GoogleShoppingParams { Query = "playstation 5" }),
            ["google_videos"] = () => _client.GoogleVideosAsync(new GoogleVideosParams { Query = "paris travel guide" }),
            ["googleadstransparency_ad"] = () => _client.GoogleadstransparencyAdAsync(new GoogleadstransparencyAdParams { Query = "https://adstransparency.google.com/advertiser/AR10904289436120383489/creative/CR10927354991047868417?region=FR" }),
            ["googleadstransparency_search"] = () => _client.GoogleadstransparencySearchAsync(new GoogleadstransparencySearchParams { Query = "webapi.group" }),
            ["grainger_product"] = () => _client.GraingerProductAsync(new GraingerProductParams { Query = "3FRU1" }),
            ["grainger_search"] = () => _client.GraingerSearchAsync(new GraingerSearchParams { Query = "carolina" }),
            ["greenhouse_job"] = () => _client.GreenhouseJobAsync(new GreenhouseJobParams { Query = "discord/8806482002 or https://job-boards.greenhouse.io/discord/jobs/8806482002." }),
            ["greenhouse_search"] = () => _client.GreenhouseSearchAsync(new GreenhouseSearchParams { Query = "discord. A job URL returns 400." }),
            ["grist_article"] = () => _client.GristArticleAsync(new GristArticleParams { Query = "https://grist.org/culture/carspreading-suvs-fuel-economy-regulations/" }),
            ["grist_search"] = () => _client.GristSearchAsync(new GristSearchParams()),
            ["grocerydive_article"] = () => _client.GrocerydiveArticleAsync(new GrocerydiveArticleParams { Query = "https://www.grocerydive.com/news/the-friday-checkout-thanksgiving-foot-traffic-grocery-supermarkets/876347/" }),
            ["grocerydive_search"] = () => _client.GrocerydiveSearchAsync(new GrocerydiveSearchParams()),
            ["gsaelibrary_contract"] = () => _client.GsaelibraryContractAsync(new GsaelibraryContractParams { Query = "https://www.gsaelibrary.gsa.gov/ElibMain/contractorInfo.do?contractNumber=GS-07F-0239T&contractorName=US+RADAR+INC&executeQuery=YES" }),
            ["gsaelibrary_search"] = () => _client.GsaelibrarySearchAsync(new GsaelibrarySearchParams { Query = "radar" }),
            ["guloggratis_ad"] = () => _client.GuloggratisAdAsync(new GuloggratisAdParams { Query = "https://www.guloggratis.dk/annonce/725ecc01-5d7b-4020-b9fb-c3c0de7126f7/dame-cykel" }),
            ["guloggratis_search"] = () => _client.GuloggratisSearchAsync(new GuloggratisSearchParams { Query = "cykel" }),
            ["gumtree_ad"] = () => _client.GumtreeAdAsync(new GumtreeAdParams { Query = "https://www.gumtree.com/p/other-bikes/2025-giant-ar1-medium-gravel-bike/1805940481" }),
            ["gumtree_search"] = () => _client.GumtreeSearchAsync(new GumtreeSearchParams { Query = "bicycle" }),
            ["haaretz_article"] = () => _client.HaaretzArticleAsync(new HaaretzArticleParams { Query = "https://www.haaretz.com/israel-news/israel-politics/2026-12-06/ty-article/.premium/eisenkot-set-to-announce-government-sunday-eyes-monday-swearing-in/000001a2-4a64-df29-afbb-7fed9a7d0000" }),
            ["haaretz_search"] = () => _client.HaaretzSearchAsync(new HaaretzSearchParams()),
            ["hackernews_item"] = () => _client.HackernewsItemAsync(new HackernewsItemParams { Query = "1" }),
            ["hackernews_search"] = () => _client.HackernewsSearchAsync(new HackernewsSearchParams { Query = "python" }),
            ["hackernews_user"] = () => _client.HackernewsUserAsync(new HackernewsUserParams { Query = "pg" }),
            ["healthcaredive_article"] = () => _client.HealthcarediveArticleAsync(new HealthcarediveArticleParams { Query = "https://www.healthcaredive.com/news/most-seniors-dont-know-about-medicares-glp-1-pilot/876469/" }),
            ["healthcaredive_search"] = () => _client.HealthcarediveSearchAsync(new HealthcarediveSearchParams()),
            ["hermes_product"] = () => _client.HermesProductAsync(new HermesProductParams { Query = "test" }),
            ["hindustantimes_article"] = () => _client.HindustantimesArticleAsync(new HindustantimesArticleParams { Query = "https://tech.hindustantimes.com/ht-verified/home-appliances/xiaomi-mijia-smart-air-purifier-6-review-i-tested-its-performance-during-peak-pollution-days-ht-verified-71796034518886.html" }),
            ["hindustantimes_search"] = () => _client.HindustantimesSearchAsync(new HindustantimesSearchParams()),
            ["hm_product"] = () => _client.HmProductAsync(new HmProductParams { Query = "test" }),
            ["hm_search"] = () => _client.HmSearchAsync(new HmSearchParams { Query = "test" }),
            ["hollywoodreporter_article"] = () => _client.HollywoodreporterArticleAsync(new HollywoodreporterArticleParams { Query = "https://www.hollywoodreporter.com/movies/movie-news/2026-la-film-critics-association-awards-winners-1236769190/" }),
            ["hollywoodreporter_search"] = () => _client.HollywoodreporterSearchAsync(new HollywoodreporterSearchParams()),
            ["homestra_ad"] = () => _client.HomestraAdAsync(new HomestraAdParams { Query = "https://homestra.com/property/charming-4-bedroom-stone-house-with-historic-towers-in-idyllic-french-village/" }),
            ["homestra_search"] = () => _client.HomestraSearchAsync(new HomestraSearchParams { Query = "https://homestra.com/list/houses-for-sale/?maximum-price=900000&minimum-price=75000&page=1" }),
            ["housingwire_article"] = () => _client.HousingwireArticleAsync(new HousingwireArticleParams { Query = "https://www.housingwire.com/articles/2026-mega-brokerages-ma/" }),
            ["housingwire_search"] = () => _client.HousingwireSearchAsync(new HousingwireSearchParams()),
            ["hrdive_article"] = () => _client.HrdiveArticleAsync(new HrdiveArticleParams { Query = "https://www.hrdive.com/news/employees-are-staying-at-their-jobs-longer-as-hiring-and-quitting-slow/876444/" }),
            ["hrdive_search"] = () => _client.HrdiveSearchAsync(new HrdiveSearchParams()),
            ["huffpost_article"] = () => _client.HuffpostArticleAsync(new HuffpostArticleParams { Query = "https://www.huffpost.com/entry/2026-tv-shows-movies-trailers_l_695d5381e4b0b1914ed1ce5b/liveblog_6ace7c52e4b0649434791616" }),
            ["huffpost_search"] = () => _client.HuffpostSearchAsync(new HuffpostSearchParams()),
            ["huggingface_model"] = () => _client.HuggingfaceModelAsync(new HuggingfaceModelParams { Query = "google-bert/bert-base-uncased" }),
            ["huggingface_search"] = () => _client.HuggingfaceSearchAsync(new HuggingfaceSearchParams { Query = "bert" }),
            ["huuto_ad"] = () => _client.HuutoAdAsync(new HuutoAdParams { Query = "https://www.huuto.net/kohteet/kiss-kirja/655226938" }),
            ["huuto_search"] = () => _client.HuutoSearchAsync(new HuutoSearchParams { Query = "kirja" }),
            ["idealista_property"] = () => _client.IdealistaPropertyAsync(new IdealistaPropertyParams { Query = "https://www.idealista.com/fr/inmueble/111463799/" }),
            ["idealista_provinces"] = () => _client.IdealistaProvincesAsync(new IdealistaProvincesParams()),
            ["idealista_search"] = () => _client.IdealistaSearchAsync(new IdealistaSearchParams { Query = "https://www.idealista.com/venta-viviendas/barcelona/ciutat-vella/la-barceloneta/" }),
            ["idealo_product"] = () => _client.IdealoProductAsync(new IdealoProductParams { Query = "https://www.idealo.es/precios/205227870/asics-novablast-5-1011b974.html" }),
            ["idealo_search"] = () => _client.IdealoSearchAsync(new IdealoSearchParams { Query = "maison" }),
            ["ign_article"] = () => _client.IgnArticleAsync(new IgnArticleParams { Query = "https://fr.ign.com/fortnite/94511/fortnite-infinite-lance-un-nouvelle-ere-avec-des-changements-majeurs-au-gameplay-presentes-dans-le-t" }),
            ["ign_search"] = () => _client.IgnSearchAsync(new IgnSearchParams()),
            ["ikea_product"] = () => _client.IkeaProductAsync(new IkeaProductParams { Query = "https://www.ikea.com/fr/fr/p/gladhoejden-bureau-assis-debout-blanc-30493939/" }),
            ["ikea_search"] = () => _client.IkeaSearchAsync(new IkeaSearchParams { Query = "https://www.ikea.com/fr/fr/search/?q=meuble" }),
            ["immobilienscout24_property"] = () => _client.Immobilienscout24PropertyAsync(new Immobilienscout24PropertyParams { Query = "168052908" }),
            ["immobilienscout24_search"] = () => _client.Immobilienscout24SearchAsync(new Immobilienscout24SearchParams { Query = "berlin/berlin" }),
            ["immoscout24ch_search"] = () => _client.Immoscout24chSearchAsync(new Immoscout24chSearchParams { Query = "zurich" }),
            ["immowelt_property"] = () => _client.ImmoweltPropertyAsync(new ImmoweltPropertyParams { Query = "https://www.immowelt.de/expose/65de0309-bf41-48ce-86fd-6a3441fd0487" }),
            ["immowelt_search"] = () => _client.ImmoweltSearchAsync(new ImmoweltSearchParams { Query = "https://www.immowelt.de/suche/mieten/wohnung/deutschland/ad02de1" }),
            ["imoveisweb_property"] = () => _client.ImoveiswebPropertyAsync(new ImoveiswebPropertyParams { Query = "https://www.imoveisweb.com.br/imoveis/casas/3151/" }),
            ["imoveisweb_search"] = () => _client.ImoveiswebSearchAsync(new ImoveiswebSearchParams { Query = "casas" }),
            ["indeed_company_info"] = () => _client.IndeedCompanyInfoAsync(new IndeedCompanyInfoParams { Query = "Proman-1" }),
            ["indeed_company_search"] = () => _client.IndeedCompanySearchAsync(new IndeedCompanySearchParams { Query = "airbus" }),
            ["indeed_job_info"] = () => _client.IndeedJobInfoAsync(new IndeedJobInfoParams { Query = "585181841cb618e0" }),
            ["indeed_job_salary"] = () => _client.IndeedJobSalaryAsync(new IndeedJobSalaryParams { Query = "ingénieur-etudes-et-développement" }),
            ["indeed_job_search"] = () => _client.IndeedJobSearchAsync(new IndeedJobSearchParams { Query = "developpeur python" }),
            ["independent_article"] = () => _client.IndependentArticleAsync(new IndependentArticleParams { Query = "https://www.independent.co.uk/sport/football/man-city-guilty-verdict-appeal-premier-league-full-decision-b3097547.html" }),
            ["independent_search"] = () => _client.IndependentSearchAsync(new IndependentSearchParams()),
            ["indiehackers_product"] = () => _client.IndiehackersProductAsync(new IndiehackersProductParams { Query = "bannerbear" }),
            ["indiehackers_search"] = () => _client.IndiehackersSearchAsync(new IndiehackersSearchParams { Query = "bannerbear" }),
            ["inet_product"] = () => _client.InetProductAsync(new InetProductParams { Query = "4306287. A search link returns 400." }),
            ["inet_search"] = () => _client.InetSearchAsync(new InetSearchParams { Query = "test" }),
            ["inkstick_article"] = () => _client.InkstickArticleAsync(new InkstickArticleParams { Query = "https://inkstickmedia.com/behind-the-persistent-myth-of-the-us-armys-patriot-missiles/" }),
            ["inkstick_search"] = () => _client.InkstickSearchAsync(new InkstickSearchParams()),
            ["inman_article"] = () => _client.InmanArticleAsync(new InmanArticleParams { Query = "https://www.inman.com" }),
            ["inman_search"] = () => _client.InmanSearchAsync(new InmanSearchParams()),
            ["inmuebles24_ad"] = () => _client.Inmuebles24AdAsync(new Inmuebles24AdParams { Query = "https://www.inmuebles24.com/propiedades/clasificado/veclapin-pent-house-venta-col.-polanco-iv-seccion-148665811.html" }),
            ["inmuebles24_search"] = () => _client.Inmuebles24SearchAsync(new Inmuebles24SearchParams { Query = "departamentos en venta en ciudad de mexico" }),
            ["insideclimatenews_article"] = () => _client.InsideclimatenewsArticleAsync(new InsideclimatenewsArticleParams { Query = "https://insideclimatenews.org/news/06122026/plastic-waste-burning-pollution/" }),
            ["insideclimatenews_search"] = () => _client.InsideclimatenewsSearchAsync(new InsideclimatenewsSearchParams()),
            ["instagram_post_info"] = () => _client.InstagramPostInfoAsync(new InstagramPostInfoParams { Query = "https://www.instagram.com/p/CshTQQlMGMl" }),
            ["instagram_user_info"] = () => _client.InstagramUserInfoAsync(new InstagramUserInfoParams { Query = "https://www.instagram.com/example-user/" }),
            ["intermarche_product"] = () => _client.IntermarcheProductAsync(new IntermarcheProductParams { Query = "https://www.intermarche.com/produit/flan-patissier-cuit-&-dore-au-four/3250391522828", ShopId = "11301" }),
            ["intermarche_search"] = () => _client.IntermarcheSearchAsync(new IntermarcheSearchParams { Query = "lait", ShopId = "11301" }),
            ["intersport_product"] = () => _client.IntersportProductAsync(new IntersportProductParams { Query = "https://www.intersport.fr/blancetvert-chaussures_de_running_homme_pegasus_plus2-nike-p-IM2541~VZE/" }),
            ["intersport_search"] = () => _client.IntersportSearchAsync(new IntersportSearchParams { Query = "nike" }),
            ["jamesedition_property"] = () => _client.JameseditionPropertyAsync(new JameseditionPropertyParams { Query = "test" }),
            ["jamesedition_search"] = () => _client.JameseditionSearchAsync(new JameseditionSearchParams { Query = "villa" }),
            ["jeuneafrique_article"] = () => _client.JeuneafriqueArticleAsync(new JeuneafriqueArticleParams { Query = "https://www.jeuneafrique.com/1868187/politique/sahel-pourquoi-neuf-pays-europeens-veulent-renouer-avec-laes-contre-lavis-de-paris/" }),
            ["jeuneafrique_search"] = () => _client.JeuneafriqueSearchAsync(new JeuneafriqueSearchParams()),
            ["jeuxvideo_article"] = () => _client.JeuxvideoArticleAsync(new JeuxvideoArticleParams { Query = "https://www.jeuxvideo.com/news/2115685/carte-gta-6-quelle-interactive-map-de-vice-city-et-de-leonida-utiliser.htm" }),
            ["jeuxvideo_search"] = () => _client.JeuxvideoSearchAsync(new JeuxvideoSearchParams()),
            ["jobs"] = () => _client.JobsAsync(new JobsParams { Id = "test" }),
            ["jofogas_ad"] = () => _client.JofogasAdAsync(new JofogasAdParams { Query = "https://www.jofogas.hu/budapest/Iphone_Duo___A_Legnagyobb_Tarhely_2TB_Az_1_TB_Aron______Garancia_Feher_162867450.htm" }),
            ["jofogas_search"] = () => _client.JofogasSearchAsync(new JofogasSearchParams { Query = "iphone" }),
            ["joybuy_product"] = () => _client.JoybuyProductAsync(new JoybuyProductParams { Query = "test" }),
            ["joybuy_search"] = () => _client.JoybuySearchAsync(new JoybuySearchParams { Query = "test" }),
            ["kffhealthnews_article"] = () => _client.KffhealthnewsArticleAsync(new KffhealthnewsArticleParams { Query = "https://kffhealthnews.org/news/mifepristone-medication-abortion-pill-trump-fda/" }),
            ["kffhealthnews_search"] = () => _client.KffhealthnewsSearchAsync(new KffhealthnewsSearchParams()),
            ["kick_user_info"] = () => _client.KickUserInfoAsync(new KickUserInfoParams { Query = "https://kick.com/example-user" }),
            ["kijiji_ad"] = () => _client.KijijiAdAsync(new KijijiAdParams { Query = "https://www.kijiji.ca/v-cell-phone-accessories/city-of-toronto/nateroso-iphone-16-case-cute-bear-honey-design/1745477275" }),
            ["kijiji_search"] = () => _client.KijijiSearchAsync(new KijijiSearchParams { Query = "https://www.kijiji.ca/b-bikes/city-of-toronto/c644l1700273" }),
            ["kleinanzeigen_ad"] = () => _client.KleinanzeigenAdAsync(new KleinanzeigenAdParams { Query = "https://www.kleinanzeigen.de/s-anzeige/luftpumpe-minipumpe-fahrrad/3597539896-217-15395" }),
            ["kleinanzeigen_search"] = () => _client.KleinanzeigenSearchAsync(new KleinanzeigenSearchParams { Query = "fahrrad" }),
            ["komplett_product"] = () => _client.KomplettProductAsync(new KomplettProductParams { Query = "https://www.komplett.no/product/1343855/mobil-tablets-klokker/mobiltelefoner/iphone-18-pro-256gb-burgundy" }),
            ["komplett_search"] = () => _client.KomplettSearchAsync(new KomplettSearchParams { Query = "iphone" }),
            ["koreaherald_article"] = () => _client.KoreaheraldArticleAsync(new KoreaheraldArticleParams { Query = "https://www.koreaherald.com/article/10960367" }),
            ["koreaherald_search"] = () => _client.KoreaheraldSearchAsync(new KoreaheraldSearchParams()),
            ["kotaku_article"] = () => _client.KotakuArticleAsync(new KotakuArticleParams { Query = "https://kotaku.com/queens-domain-has-the-worst-mimic-monster-ive-ever-seen-in-a-video-game-2001004200" }),
            ["kotaku_search"] = () => _client.KotakuSearchAsync(new KotakuSearchParams()),
            ["krebs_article"] = () => _client.KrebsArticleAsync(new KrebsArticleParams { Query = "https://krebsonsecurity.com/2026/12/lawmakers-probe-data-security-at-id-verification-firms/" }),
            ["krebs_search"] = () => _client.KrebsSearchAsync(new KrebsSearchParams()),
            ["kroger_product"] = () => _client.KrogerProductAsync(new KrogerProductParams { Query = "0001111040101" }),
            ["kroger_search"] = () => _client.KrogerSearchAsync(new KrogerSearchParams { Query = "milk" }),
            ["lacroix_article"] = () => _client.LacroixArticleAsync(new LacroixArticleParams { Query = "https://www.la-croix.com/Monde/Ameriques/Le-Bresil-pays-secoue-affaires-corruption" }),
            ["lacroix_search"] = () => _client.LacroixSearchAsync(new LacroixSearchParams()),
            ["lamudi_ad"] = () => _client.LamudiAdAsync(new LamudiAdParams { Query = "https://www.lamudi.com.ph/property/41032-73-626c638217d1-1d2a-1985488-907f-7802" }),
            ["lamudi_search"] = () => _client.LamudiSearchAsync(new LamudiSearchParams()),
            ["latimes_article"] = () => _client.LatimesArticleAsync(new LatimesArticleParams { Query = "https://www.latimes.com/world-nation/story/2026-12-06/senate-democratic-leader-chuck-schumer-wont-run-in-2028-ending-career-thats-shaped-his-party" }),
            ["latimes_search"] = () => _client.LatimesSearchAsync(new LatimesSearchParams()),
            ["launchingnext_search"] = () => _client.LaunchingnextSearchAsync(new LaunchingnextSearchParams { Query = "ai" }),
            ["launchingnext_startup"] = () => _client.LaunchingnextStartupAsync(new LaunchingnextStartupParams { Query = "https://www.launchingnext.com/s/geoutil-com/199876/" }),
            ["leboncoin_ad"] = () => _client.LeboncoinAdAsync(new LeboncoinAdParams { Query = "3012186547" }),
            ["leboncoin_search"] = () => _client.LeboncoinSearchAsync(new LeboncoinSearchParams { Query = "https://www.leboncoin.fr/c/offres_d_emploi?locations=Paris_75015__48.84105_2.29926_2747" }),
            ["leboncoin_search_api"] = () => _client.LeboncoinSearchApiAsync(new LeboncoinSearchApiParams()),
            ["lefigaro_article"] = () => _client.LefigaroArticleAsync(new LefigaroArticleParams { Query = "https://immobilier.lefigaro.fr/article/notre-apport-etait-beaucoup-trop-juste-comment-ils-sont-devenus-proprietaires-sans-passer-par-les-banques-20261205" }),
            ["lefigaro_search"] = () => _client.LefigaroSearchAsync(new LefigaroSearchParams()),
            ["lego_product"] = () => _client.LegoProductAsync(new LegoProductParams { Query = "test" }),
            ["lego_search"] = () => _client.LegoSearchAsync(new LegoSearchParams { Query = "test" }),
            ["lemonde_article"] = () => _client.LemondeArticleAsync(new LemondeArticleParams { Query = "https://www.lemonde.fr/planete/article/2026/12/06/jo-d-hiver-2030-des-associations-de-defense-de-l-environnement-demandent-l-annulation-de-la-carte-des-sites-retenus-pour-les-epreuves_6818832_3244.html" }),
            ["lemonde_search"] = () => _client.LemondeSearchAsync(new LemondeSearchParams()),
            ["lenovo_product"] = () => _client.LenovoProductAsync(new LenovoProductParams { Query = "https://www.lenovo.com/fr/fr/p/workstations/thinkstationp/thinkstation-p5-gen-2-intel-tower-workstation/len102s0024" }),
            ["lenovo_search"] = () => _client.LenovoSearchAsync(new LenovoSearchParams { Query = "thinkpad" }),
            ["leparisien_article"] = () => _client.LeparisienArticleAsync(new LeparisienArticleParams { Query = "https://www.leparisien.fr/elections/presidentielle/capitalisme-algorithmique-attaques-contre-melenchon-proportionnelle-ce-quil-faut-retenir-du-premier-grand-meeting-de-raphael-glucksmann-06-12-2026-HCNICXIUERESTI2SLLJWJ7FA4U.php" }),
            ["leparisien_search"] = () => _client.LeparisienSearchAsync(new LeparisienSearchParams()),
            ["lequipe_article"] = () => _client.LequipeArticleAsync(new LequipeArticleParams { Query = "https://www.lequipe.fr/stories/retro/2026" }),
            ["lequipe_search"] = () => _client.LequipeSearchAsync(new LequipeSearchParams()),
            ["leroymerlin_product"] = () => _client.LeroymerlinProductAsync(new LeroymerlinProductParams { Query = "https://www.leroymerlin.fr/produits/bobine-soudure-63378273.html" }),
            ["leroymerlin_search"] = () => _client.LeroymerlinSearchAsync(new LeroymerlinSearchParams { Query = "perceuse" }),
            ["lesechos_article"] = () => _client.LesechosArticleAsync(new LesechosArticleParams { Query = "https://www.lesechos.fr/politique-societe/politique/presidentielle-2027-philippe-attal-et-retailleau-daccord-pour-debattre-devant-les-parlementaires-la-pression-monte-sur-lisnard-2266411" }),
            ["lesechos_search"] = () => _client.LesechosSearchAsync(new LesechosSearchParams()),
            ["lexpress_article"] = () => _client.LexpressArticleAsync(new LexpressArticleParams { Query = "https://www.lexpress.fr/monde/europe/roman-dobrokhotov-journaliste-dinvestigation-russe-je-doute-que-le-fsb-reste-entierement-loyal-a-TT4MTIPYVFGKHJ4IPTIVKJXGHA/" }),
            ["lexpress_search"] = () => _client.LexpressSearchAsync(new LexpressSearchParams()),
            ["lidl_product"] = () => _client.LidlProductAsync(new LidlProductParams { Query = "100397447" }),
            ["lidl_search"] = () => _client.LidlSearchAsync(new LidlSearchParams { Query = "perceuse" }),
            ["linkedin_company_info"] = () => _client.LinkedinCompanyInfoAsync(new LinkedinCompanyInfoParams()),
            ["linkedin_job_count"] = () => _client.LinkedinJobCountAsync(new LinkedinJobCountParams()),
            ["linkedin_job_info"] = () => _client.LinkedinJobInfoAsync(new LinkedinJobInfoParams { Query = "https://www.linkedin.com/jobs/view/4390885746" }),
            ["linkedin_job_search"] = () => _client.LinkedinJobSearchAsync(new LinkedinJobSearchParams()),
            ["linkedin_job_suggest"] = () => _client.LinkedinJobSuggestAsync(new LinkedinJobSuggestParams { Query = "Air" }),
            ["linkedin_post_info"] = () => _client.LinkedinPostInfoAsync(new LinkedinPostInfoParams { Query = "https://www.linkedin.com/posts/tanyalindsay_we-have-been-building-a-web3-gaming-platform-activity-7027826235833520128-m0GW" }),
            ["linkedin_product_info"] = () => _client.LinkedinProductInfoAsync(new LinkedinProductInfoParams { Query = "https://www.linkedin.com/products/15five" }),
            ["linkedin_profile_info"] = () => _client.LinkedinProfileInfoAsync(new LinkedinProfileInfoParams { Query = "https://www.linkedin.com/in/example-user" }),
            ["linkedinadlibrary_ad"] = () => _client.LinkedinadlibraryAdAsync(new LinkedinadlibraryAdParams { Query = "https://www.linkedin.com/ad-library/detail/1585536544" }),
            ["linkedinadlibrary_search"] = () => _client.LinkedinadlibrarySearchAsync(new LinkedinadlibrarySearchParams()),
            ["lobs_article"] = () => _client.LobsArticleAsync(new LobsArticleParams { Query = "https://www.nouvelobs.com/societe/20261206.OBS158297/telethon-crash-d-un-f-16-en-iran-bras-de-fer-entre-melenchon-et-bfmtv-les-cinq-infos-a-retenir-du-week-end.html" }),
            ["lobs_search"] = () => _client.LobsSearchAsync(new LobsSearchParams()),
            ["loopnet_property"] = () => _client.LoopnetPropertyAsync(new LoopnetPropertyParams { Query = "test" }),
            ["loopnet_search"] = () => _client.LoopnetSearchAsync(new LoopnetSearchParams { Query = "New York, NY" }),
            ["macys_product"] = () => _client.MacysProductAsync(new MacysProductParams { Query = "test" }),
            ["macys_search"] = () => _client.MacysSearchAsync(new MacysSearchParams { Query = "test" }),
            ["maersk_tracking"] = () => _client.MaerskTrackingAsync(new MaerskTrackingParams { Query = "MMAU1155207" }),
            ["mango_product"] = () => _client.MangoProductAsync(new MangoProductParams { Query = "test" }),
            ["mango_search"] = () => _client.MangoSearchAsync(new MangoSearchParams { Query = "test" }),
            ["manomano_product"] = () => _client.ManomanoProductAsync(new ManomanoProductParams { Query = "https://www.manomano.fr/p/perceuse-visseuse-lxt-makita-18-v-3-ah-84523637?product_id=158588345" }),
            ["manomano_product_offer"] = () => _client.ManomanoProductOfferAsync(new ManomanoProductOfferParams { Query = "158588345" }),
            ["manomano_search"] = () => _client.ManomanoSearchAsync(new ManomanoSearchParams { Query = "https://www.manomano.fr/perceuse-1146" }),
            ["marianne_article"] = () => _client.MarianneArticleAsync(new MarianneArticleParams { Query = "https://www.marianne.net/culture/laurent-baffie-je-deteste-les-asterix-publies-apres-albert-uderzo" }),
            ["marianne_search"] = () => _client.MarianneSearchAsync(new MarianneSearchParams()),
            ["marketingdive_article"] = () => _client.MarketingdiveArticleAsync(new MarketingdiveArticleParams { Query = "https://www.marketingdive.com/news/abercrombie-fitch-casts-real-life-off-campus-couple-for-holiday-campaig/876264/" }),
            ["marketingdive_search"] = () => _client.MarketingdiveSearchAsync(new MarketingdiveSearchParams()),
            ["marktplaats_ad"] = () => _client.MarktplaatsAdAsync(new MarktplaatsAdParams { Query = "https://www.marktplaats.nl/v/fietsen-en-brommers/elektrische-fietsen/a1532852892-koga-e-nova-evo-pt-pro-maat-l" }),
            ["marktplaats_search"] = () => _client.MarktplaatsSearchAsync(new MarktplaatsSearchParams { Query = "fiets" }),
            ["mascus_ad"] = () => _client.MascusAdAsync(new MascusAdParams { Query = "https://www.mascus.fr/travaux-publics/broyeur-dechets/doppstadt-ak-435-profi/hocmgmfi.html" }),
            ["mascus_search"] = () => _client.MascusSearchAsync(new MascusSearchParams { Query = "https://www.mascus.be/bouw/graafmachines/be,country.html" }),
            ["mediamarkt_product"] = () => _client.MediamarktProductAsync(new MediamarktProductParams { Query = "https://www.mediamarkt.ch/fr/product/_apple-iphone-15-2203371.html" }),
            ["mediamarkt_search"] = () => _client.MediamarktSearchAsync(new MediamarktSearchParams { Query = "iphone" }),
            ["mekonomen_product"] = () => _client.MekonomenProductAsync(new MekonomenProductParams { Query = "https://www.mekonomen.se/oljefilter-mahle-12669993" }),
            ["mekonomen_search"] = () => _client.MekonomenSearchAsync(new MekonomenSearchParams { Query = "oljefilter" }),
            ["mercari_item"] = () => _client.MercariItemAsync(new MercariItemParams { Query = "https://jp.mercari.com/item/m34774590155" }),
            ["mercari_search"] = () => _client.MercariSearchAsync(new MercariSearchParams { Query = "https://japan.us.mercari.com/en/search?keyword=dz" }),
            ["microlaunch_product"] = () => _client.MicrolaunchProductAsync(new MicrolaunchProductParams { Query = "https://microlaunch.net/p/koru" }),
            ["microlaunch_search"] = () => _client.MicrolaunchSearchAsync(new MicrolaunchSearchParams { Query = "notes" }),
            ["micromania_product"] = () => _client.MicromaniaProductAsync(new MicromaniaProductParams { Query = "162114" }),
            ["micromania_search"] = () => _client.MicromaniaSearchAsync(new MicromaniaSearchParams { Query = "zelda" }),
            ["milanuncios_search"] = () => _client.MilanunciosSearchAsync(new MilanunciosSearchParams { Query = "bicicleta" }),
            ["mobile_ad"] = () => _client.MobileAdAsync(new MobileAdParams { Query = "455111824" }),
            ["mobile_search"] = () => _client.MobileSearchAsync(new MobileSearchParams { Query = "20100" }),
            ["mongabay_article"] = () => _client.MongabayArticleAsync(new MongabayArticleParams { Query = "https://news.mongabay.com/short-article/2026/12/world-soil-day-sustainability-for-the-soil-that-sustains-us/" }),
            ["mongabay_search"] = () => _client.MongabaySearchAsync(new MongabaySearchParams()),
            ["morele_product"] = () => _client.MoreleProductAsync(new MoreleProductParams { Query = "https://www.morele.net/laptop-lenovo-thinkbook-15-iil-20sm000fpb-6721152/" }),
            ["morele_search"] = () => _client.MoreleSearchAsync(new MoreleSearchParams { Query = "laptop" }),
            ["motherjones_article"] = () => _client.MotherjonesArticleAsync(new MotherjonesArticleParams { Query = "https://www.motherjones.com/environment/2026/12/war-gaming-role-playing-simulation-scenario-climate-experts-amoc-current-collapse-effects/" }),
            ["motherjones_search"] = () => _client.MotherjonesSearchAsync(new MotherjonesSearchParams()),
            ["motor1_article"] = () => _client.Motor1ArticleAsync(new Motor1ArticleParams { Query = "https://www.motor1.com/news/817916/2027-nissan-skyline-camouflaged-prototype/" }),
            ["motor1_search"] = () => _client.Motor1SearchAsync(new Motor1SearchParams()),
            ["mrbricolage_suggest"] = () => _client.MrbricolageSuggestAsync(new MrbricolageSuggestParams { Query = "marteau" }),
            ["msc_search"] = () => _client.MscSearchAsync(new MscSearchParams()),
            ["myntra_product"] = () => _client.MyntraProductAsync(new MyntraProductParams { Query = "https://www.myntra.com/casual-shoes/hrx+by+hrithik+roshan/hrx-by-hrithik-roshan-unisex-back-to-school-shoes/29553912/buy" }),
            ["myntra_search"] = () => _client.MyntraSearchAsync(new MyntraSearchParams { Query = "shoes" }),
            ["nationalmortgagenews_article"] = () => _client.NationalmortgagenewsArticleAsync(new NationalmortgagenewsArticleParams { Query = "https://www.nationalmortgagenews.com/opinion/2023-24-dscr-vintages-are-souring-rethink-who-services-them" }),
            ["nationalmortgagenews_search"] = () => _client.NationalmortgagenewsSearchAsync(new NationalmortgagenewsSearchParams()),
            ["nbcnews_article"] = () => _client.NbcnewsArticleAsync(new NbcnewsArticleParams { Query = "https://www.nbcnews.com/politics/2028-election/2028-dress-rehearsal-democratic-governors-unite-point-one-president-rcna612363" }),
            ["nbcnews_search"] = () => _client.NbcnewsSearchAsync(new NbcnewsSearchParams()),
            ["newegg_product"] = () => _client.NeweggProductAsync(new NeweggProductParams { Query = "N82E16823126188" }),
            ["newegg_search"] = () => _client.NeweggSearchAsync(new NeweggSearchParams { Query = "logitech keyboard" }),
            ["news24_article"] = () => _client.News24ArticleAsync(new News24ArticleParams { Query = "https://www.news24.com/politics/ramokgopas-call-for-early-anc-conference-is-a-red-herring-her-colleagues-say-20261206-0944" }),
            ["news24_search"] = () => _client.News24SearchAsync(new News24SearchParams()),
            ["newsweek_article"] = () => _client.NewsweekArticleAsync(new NewsweekArticleParams { Query = "https://www.newsweek.com/political-indoctrination-public-schools-civics-education-12795472" }),
            ["newsweek_search"] = () => _client.NewsweekSearchAsync(new NewsweekSearchParams()),
            ["nike_product"] = () => _client.NikeProductAsync(new NikeProductParams { Query = "test" }),
            ["northdata_company"] = () => _client.NorthdataCompanyAsync(new NorthdataCompanyParams { Query = "Maison Boinaud" }),
            ["northdata_search"] = () => _client.NorthdataSearchAsync(new NorthdataSearchParams { Query = "BMW" }),
            ["nos_article"] = () => _client.NosArticleAsync(new NosArticleParams { Query = "https://nos.nl/artikel/2642570-verstappen-wint-seizoensfinale-in-abu-dhabi-dankzij-inhaalactie-in-voorlaatste-ronde" }),
            ["nos_search"] = () => _client.NosSearchAsync(new NosSearchParams()),
            ["novethic_article"] = () => _client.NovethicArticleAsync(new NovethicArticleParams { Query = "https://www.novethic.fr/environnement/transition-energetique/2050-la-france-a-les-moyens-datteindre-la-neutralite-carbone-avec-ou-sans-nouveau-nucleaire" }),
            ["novethic_search"] = () => _client.NovethicSearchAsync(new NovethicSearchParams()),
            ["npi_provider"] = () => _client.NpiProviderAsync(new NpiProviderParams { Query = "test" }),
            ["npi_search"] = () => _client.NpiSearchAsync(new NpiSearchParams()),
            ["npr_article"] = () => _client.NprArticleAsync(new NprArticleParams { Query = "https://www.npr.org/2026/12/06/nx-s1-6064107/israel-new-prime-minister-eisenkot" }),
            ["npr_search"] = () => _client.NprSearchAsync(new NprSearchParams()),
            ["nypost_article"] = () => _client.NypostArticleAsync(new NypostArticleParams { Query = "https://nypost.com/2026/12/06/us-news/new-york-sen-chuck-schumer-to-retire-in-2028-its-time-to-pass-the-torch/" }),
            ["nypost_search"] = () => _client.NypostSearchAsync(new NypostSearchParams()),
            ["oceanio_search"] = () => _client.OceanioSearchAsync(new OceanioSearchParams { Query = "google.com" }),
            ["offerup_search"] = () => _client.OfferupSearchAsync(new OfferupSearchParams { Query = "bike" }),
            ["olx_ad"] = () => _client.OlxAdAsync(new OlxAdParams { Query = "https://sp.olx.com.br/grande-campinas/games/consoles-de-video-game/playstation-2-fat-destrav-lindo-leitor-novo-1553134354" }),
            ["olx_search"] = () => _client.OlxSearchAsync(new OlxSearchParams { Query = "playstation 2" }),
            ["openhunts_product"] = () => _client.OpenhuntsProductAsync(new OpenhuntsProductParams { Query = "ai-agents-marketplace" }),
            ["openhunts_search"] = () => _client.OpenhuntsSearchAsync(new OpenhuntsSearchParams { Query = "https://openhunts.com/" }),
            ["opisto_product"] = () => _client.OpistoProductAsync(new OpistoProductParams { Query = "https://www.opisto.com/es/auto/ficha-del-producto/132838597/alternador-mercedes-benz-clase-c" }),
            ["opisto_search"] = () => _client.OpistoSearchAsync(new OpistoSearchParams { Query = "A6421540402" }),
            ["oscaro_product"] = () => _client.OscaroProductAsync(new OscaroProductParams { Query = "https://www.oscaro.com/huile-moteur-motul-102208-15213891-1862-p" }),
            ["oscaro_search"] = () => _client.OscaroSearchAsync(new OscaroSearchParams { Query = "moteur ai" }),
            ["ouestfrance_article"] = () => _client.OuestfranceArticleAsync(new OuestfranceArticleParams { Query = "https://www.ouest-france.fr/leditiondusoir/2026-12-04/comment-fabrique-t-on-le-sucre-on-a-visite-l-une-des-19-usines-francaises-voici-les-secrets-d-une-recette-inchangee-depuis-200-ans-2089cbff-84ff-4c2f-b57a-4768c710c90d" }),
            ["ouestfrance_search"] = () => _client.OuestfranceSearchAsync(new OuestfranceSearchParams()),
            ["ovoko_ad"] = () => _client.OvokoAdAsync(new OvokoAdParams { Query = "https://rrr.lt/en/used-part/gak17092-17427526824-bmw-5-e60-e61-electric-radiator-cooling-fan" }),
            ["ovoko_search"] = () => _client.OvokoSearchAsync(new OvokoSearchParams { Query = "https://rrr.lt/en/search?q=17427526824" }),
            ["owler_company_info"] = () => _client.OwlerCompanyInfoAsync(new OwlerCompanyInfoParams { Query = "https://owler.com/company/tesla" }),
            ["owler_search"] = () => _client.OwlerSearchAsync(new OwlerSearchParams { Query = "tesla" }),
            ["pagesjaunes_page_info"] = () => _client.PagesjaunesPageInfoAsync(new PagesjaunesPageInfoParams { Query = "https://www.pagesjaunes.fr/pros/56824689" }),
            ["pagesjaunes_search"] = () => _client.PagesjaunesSearchAsync(new PagesjaunesSearchParams { Query = "https://www.pagesjaunes.fr/annuaire/chercherlespros?quoiqui=Dentiste&ou=Toulouse+(31000)&univers=pagesjaunes&idOu=" }),
            ["patreon_profile_info"] = () => _client.PatreonProfileInfoAsync(new PatreonProfileInfoParams { Query = "https://www.patreon.com/example-user" }),
            ["patreon_search"] = () => _client.PatreonSearchAsync(new PatreonSearchParams { Query = "creator" }),
            ["pcgamer_article"] = () => _client.PcgamerArticleAsync(new PcgamerArticleParams { Query = "https://www.pcgamer.com/black-friday-gaming-pc-deals/" }),
            ["pcgamer_search"] = () => _client.PcgamerSearchAsync(new PcgamerSearchParams()),
            ["peerlist_launch"] = () => _client.PeerlistLaunchAsync(new PeerlistLaunchParams { Query = "https://peerlist.io/pvkarty/project/ext-watch" }),
            ["peerlist_search"] = () => _client.PeerlistSearchAsync(new PeerlistSearchParams { Query = "https://peerlist.io/launchpad/2026/week/42" }),
            ["petsmart_product"] = () => _client.PetsmartProductAsync(new PetsmartProductParams { Query = "https://www.petsmart.com/dog/food/dry-food/purina-pro-plan-sensitive-skin-and-stomach-dry-dog-food-adult-salmon-and-rice-formula-digestive-health-36648.html" }),
            ["petsmart_search"] = () => _client.PetsmartSearchAsync(new PetsmartSearchParams { Query = "dog food" }),
            ["picard_product"] = () => _client.PicardProductAsync(new PicardProductParams { Query = "050314" }),
            ["picard_search"] = () => _client.PicardSearchAsync(new PicardSearchParams { Query = "patate douce" }),
            ["pinterest_user_info"] = () => _client.PinterestUserInfoAsync(new PinterestUserInfoParams { Query = "https://www.pinterest.com/username" }),
            ["pitchbook_company_info"] = () => _client.PitchbookCompanyInfoAsync(new PitchbookCompanyInfoParams { Query = "11062-99" }),
            ["pitchbook_search"] = () => _client.PitchbookSearchAsync(new PitchbookSearchParams { Query = "airbus" }),
            ["pointp_product"] = () => _client.PointpProductAsync(new PointpProductParams { Query = "https://www.pointp.fr/p/platre-isolation-ite/laine-de-verre-a-souffler-thermo-loft-knauf-insulation-sac-16-A3334230" }),
            ["pointp_search"] = () => _client.PointpSearchAsync(new PointpSearchParams { Query = "colle" }),
            ["polygon_article"] = () => _client.PolygonArticleAsync(new PolygonArticleParams { Query = "https://www.polygon.com/dnd-forgotten-realms-guide-to-the-dalelands-ed-greenwood-review-interview/" }),
            ["polygon_search"] = () => _client.PolygonSearchAsync(new PolygonSearchParams()),
            ["poshmark_product"] = () => _client.PoshmarkProductAsync(new PoshmarkProductParams { Query = "https://poshmark.com/listing/Nike-Football-Tshirt-6b1e751ace5b0aa5cc208c71" }),
            ["poshmark_search"] = () => _client.PoshmarkSearchAsync(new PoshmarkSearchParams { Query = "nike" }),
            ["prnewswire_article"] = () => _client.PrnewswireArticleAsync(new PrnewswireArticleParams { Query = "test" }),
            ["prnewswire_search"] = () => _client.PrnewswireSearchAsync(new PrnewswireSearchParams { Query = "apple" }),
            ["producthunt_product_info"] = () => _client.ProducthuntProductInfoAsync(new ProducthuntProductInfoParams { Query = "https://www.producthunt.com/products/miro" }),
            ["propublica_article"] = () => _client.PropublicaArticleAsync(new PropublicaArticleParams { Query = "https://www.propublica.org/article/private-school-enrollment-contracts-expulsions" }),
            ["propublica_search"] = () => _client.PropublicaSearchAsync(new PropublicaSearchParams()),
            ["proshop_product"] = () => _client.ProshopProductAsync(new ProshopProductParams { Query = "3071602" }),
            ["proshop_search"] = () => _client.ProshopSearchAsync(new ProshopSearchParams { Query = "ssd" }),
            ["puma_product"] = () => _client.PumaProductAsync(new PumaProductParams { Query = "test" }),
            ["puma_search"] = () => _client.PumaSearchAsync(new PumaSearchParams { Query = "test" }),
            ["quoka_ad"] = () => _client.QuokaAdAsync(new QuokaAdParams { Query = "https://www.quoka.de/anzeigen/sport-wellness/sport-fitness/fahrraeder/mountain-bikes-bmx-raeder-rennraeder/anzeige/gravelbike-scott/49fh7h091d547i8317d7g11i3e702dd2.html" }),
            ["quoka_search"] = () => _client.QuokaSearchAsync(new QuokaSearchParams { Query = "fahrrad" }),
            ["rappi_product"] = () => _client.RappiProductAsync(new RappiProductParams { Query = "test" }),
            ["rappi_search"] = () => _client.RappiSearchAsync(new RappiSearchParams { Query = "leche" }),
            ["ratemyprofessors_professor"] = () => _client.RatemyprofessorsProfessorAsync(new RatemyprofessorsProfessorParams { Query = "1064107" }),
            ["ratemyprofessors_search"] = () => _client.RatemyprofessorsSearchAsync(new RatemyprofessorsSearchParams { Query = "smith" }),
            ["realestatecomau_search"] = () => _client.RealestatecomauSearchAsync(new RealestatecomauSearchParams { Query = "Sydney, NSW" }),
            ["realtor_property"] = () => _client.RealtorPropertyAsync(new RealtorPropertyParams { Query = "https://www.realtor.com/realestateandhomes-detail/1492-E-57th-St_Brooklyn_NY_11234_M46117-61190" }),
            ["realtor_search"] = () => _client.RealtorSearchAsync(new RealtorSearchParams { Query = "https://www.realtor.com/realestateandhomes-search/New-York_NY" }),
            ["redfin_property"] = () => _client.RedfinPropertyAsync(new RedfinPropertyParams { Query = "https://www.redfin.com/WA/Seattle/1120-8th-Ave-98101/unit-1603/home/14602?region_id=16163&region_type=6" }),
            ["redfin_search"] = () => _client.RedfinSearchAsync(new RedfinSearchParams { Query = "https://www.redfin.com/city/16163/WA/Seattle" }),
            ["reichelt_product"] = () => _client.ReicheltProductAsync(new ReicheltProductParams { Query = "test" }),
            ["reichelt_search"] = () => _client.ReicheltSearchAsync(new ReicheltSearchParams { Query = "test" }),
            ["reporterre_article"] = () => _client.ReporterreArticleAsync(new ReporterreArticleParams { Query = "https://reporterre.net/Mais-que-veux-tu-planter-ici-apres-les-incendies-forestiers-et-habitants-debattent-de-l" }),
            ["reporterre_search"] = () => _client.ReporterreSearchAsync(new ReporterreSearchParams()),
            ["repubblica_article"] = () => _client.RepubblicaArticleAsync(new RepubblicaArticleParams { Query = "https://www.repubblica.it/sport/formulauno/2026/12/06/news/verstappen_vince_gp_abu_dhabi_f1-425776641/" }),
            ["repubblica_search"] = () => _client.RepubblicaSearchAsync(new RepubblicaSearchParams()),
            ["responsiblestatecraft_article"] = () => _client.ResponsiblestatecraftArticleAsync(new ResponsiblestatecraftArticleParams { Query = "https://responsiblestatecraft.org/2026-brics-summit/" }),
            ["responsiblestatecraft_search"] = () => _client.ResponsiblestatecraftSearchAsync(new ResponsiblestatecraftSearchParams()),
            ["restaurantdive_article"] = () => _client.RestaurantdiveArticleAsync(new RestaurantdiveArticleParams { Query = "https://www.restaurantdive.com/news/value-wars-end-in-defeat-quality-competition/876304/" }),
            ["restaurantdive_search"] = () => _client.RestaurantdiveSearchAsync(new RestaurantdiveSearchParams()),
            ["retaildive_article"] = () => _client.RetaildiveArticleAsync(new RetaildiveArticleParams { Query = "https://www.retaildive.com/news/rhone-tom-ford-fashion-exec-first-president-apparel-retailers-tariff-woes/876375/" }),
            ["retaildive_search"] = () => _client.RetaildiveSearchAsync(new RetaildiveSearchParams()),
            ["reuters_article"] = () => _client.ReutersArticleAsync(new ReutersArticleParams { Query = "https://www.reuters.com/technology/metas-instagram-facebook-whatsapp-down-thousands-us-users-downdetector-shows-2026-12-14/" }),
            ["reuters_search"] = () => _client.ReutersSearchAsync(new ReutersSearchParams { Query = "instagram" }),
            ["reverb_product"] = () => _client.ReverbProductAsync(new ReverbProductParams { Query = "96933467" }),
            ["reverb_search"] = () => _client.ReverbSearchAsync(new ReverbSearchParams { Query = "guitar" }),
            ["rexel_product"] = () => _client.RexelProductAsync(new RexelProductParams { Query = "https://www.rexel.fr/frx/HAGWXF122/p/71742449" }),
            ["rexel_search"] = () => _client.RexelSearchAsync(new RexelSearchParams { Query = "prise" }),
            ["rfi_article"] = () => _client.RfiArticleAsync(new RfiArticleParams { Query = "https://www.rfi.fr/en/africa/20261206-mauritius-looks-to-migrants-to-fill-jobs-as-concerns-grow-over-workers-rights" }),
            ["rfi_search"] = () => _client.RfiSearchAsync(new RfiSearchParams()),
            ["rightmove_property"] = () => _client.RightmovePropertyAsync(new RightmovePropertyParams { Query = "https://www.rightmove.co.uk/properties/172438235" }),
            ["rightmove_search"] = () => _client.RightmoveSearchAsync(new RightmoveSearchParams { Query = "Bristol" }),
            ["rockpapershotgun_article"] = () => _client.RockpapershotgunArticleAsync(new RockpapershotgunArticleParams { Query = "https://www.rockpapershotgun.com/hollow-knight-silksong-walkthrough" }),
            ["rockpapershotgun_search"] = () => _client.RockpapershotgunSearchAsync(new RockpapershotgunSearchParams()),
            ["royalcaribbean_search"] = () => _client.RoyalcaribbeanSearchAsync(new RoyalcaribbeanSearchParams()),
            ["rsonline_product"] = () => _client.RsonlineProductAsync(new RsonlineProductParams { Query = "https://uk.rs-online.com/web/p/splice-connectors/0303327" }),
            ["rsonline_search"] = () => _client.RsonlineSearchAsync(new RsonlineSearchParams { Query = "connector" }),
            ["rtbf_article"] = () => _client.RtbfArticleAsync(new RtbfArticleParams { Query = "https://www.rtbf.be/article/une-detenue-lourdement-condamnee-s-est-evadee-de-la-prison-de-haren-11826073" }),
            ["rtbf_search"] = () => _client.RtbfSearchAsync(new RtbfSearchParams()),
            ["rts_article"] = () => _client.RtsArticleAsync(new RtsArticleParams { Query = "https://www.rts.ch/info/suisse/2026/article/michael-graber-une-video-de-dispute-familiale-refait-surface-29438815.html" }),
            ["rts_search"] = () => _client.RtsSearchAsync(new RtsSearchParams()),
            ["rusi_article"] = () => _client.RusiArticleAsync(new RusiArticleParams { Query = "https://www.rusi.org/explore-our-research/publications/insights-papers/climate-security-risks-kenya-somalia-borderlands" }),
            ["rusi_search"] = () => _client.RusiSearchAsync(new RusiSearchParams()),
            ["saashub_alternatives"] = () => _client.SaashubAlternativesAsync(new SaashubAlternativesParams { Query = "https://saashub.com/notion-alternatives" }),
            ["saashub_product"] = () => _client.SaashubProductAsync(new SaashubProductParams { Query = "https://saashub.com/notion" }),
            ["saashub_search"] = () => _client.SaashubSearchAsync(new SaashubSearchParams { Query = "notion" }),
            ["scmp_article"] = () => _client.ScmpArticleAsync(new ScmpArticleParams { Query = "https://www.scmp.com/news/china/military/article/3377027/chinas-upgraded-df-17-missiles-could-reduce-us-bases-japan-ashes-report-says" }),
            ["scmp_search"] = () => _client.ScmpSearchAsync(new ScmpSearchParams()),
            ["scotusblog_article"] = () => _client.ScotusblogArticleAsync(new ScotusblogArticleParams { Query = "https://www.scotusblog.com/2026/12/live-blog-on-major-second-amendment-case-for-wednesday-december-2/" }),
            ["scotusblog_search"] = () => _client.ScotusblogSearchAsync(new ScotusblogSearchParams()),
            ["securityweek_article"] = () => _client.SecurityweekArticleAsync(new SecurityweekArticleParams { Query = "https://www.securityweek.com/microsoft-warns-of-exploited-exchange-zero-day/" }),
            ["securityweek_search"] = () => _client.SecurityweekSearchAsync(new SecurityweekSearchParams()),
            ["seek_job"] = () => _client.SeekJobAsync(new SeekJobParams { Query = "test" }),
            ["seek_search"] = () => _client.SeekSearchAsync(new SeekSearchParams { Query = "nurse" }),
            ["seekingalpha_article"] = () => _client.SeekingalphaArticleAsync(new SeekingalphaArticleParams { Query = "https://seekingalpha.com/news/4679793-howard-marks-buffett-s-lasting-lesson-for-investors-is-the-discipline-to-wait" }),
            ["seekingalpha_search"] = () => _client.SeekingalphaSearchAsync(new SeekingalphaSearchParams()),
            ["seloger_agency"] = () => _client.SelogerAgencyAsync(new SelogerAgencyParams { Query = "M4CABaoTPq6s1B6LAoxZ5n" }),
            ["seloger_agency_rent"] = () => _client.SelogerAgencyRentAsync(new SelogerAgencyRentParams { Query = "7RznN5meLVFjnybjBiLYAD" }),
            ["seloger_agency_sale"] = () => _client.SelogerAgencySaleAsync(new SelogerAgencySaleParams { Query = "7RznN5meLVFjnybjBiLYAD" }),
            ["seloger_property"] = () => _client.SelogerPropertyAsync(new SelogerPropertyParams { Query = "https://www.seloger.com/annonce/achat/nouvelle-aquitaine/gironde-33/bordeaux-33000/26681SW32D46" }),
            ["seloger_search"] = () => _client.SelogerSearchAsync(new SelogerSearchParams { Query = "https://www.seloger.com/classified-search?distributionTypes=Buy&estateTypes=House,Apartment&locations=AD08FR13100" }),
            ["sephora_product"] = () => _client.SephoraProductAsync(new SephoraProductParams { Query = "https://www.sephora.fr/p/midnight-espresso---eau-de-parfum-au-cafe-831955.html" }),
            ["sephora_search"] = () => _client.SephoraSearchAsync(new SephoraSearchParams { Query = "mascara" }),
            ["shein_product"] = () => _client.SheinProductAsync(new SheinProductParams { Query = "https://us.shein.com/Aloruh-Women-s-Elegant-Halter-Neck-Tie-Mini-Dress-p-564689578.html" }),
            ["shein_search"] = () => _client.SheinSearchAsync(new SheinSearchParams { Query = "dress" }),
            ["shophouzz_product"] = () => _client.ShophouzzProductAsync(new ShophouzzProductParams { Query = "https://shophouzz.com/products/burke-counter-stool-cognac-vegan-leather-white-oak-veneer-metal-dowel-prvw-vr-186041078" }),
            ["shopify_apps"] = () => _client.ShopifyAppsAsync(new ShopifyAppsParams { Query = "https://apps.shopify.com/judgeme" }),
            ["shopify_catalog"] = () => _client.ShopifyCatalogAsync(new ShopifyCatalogParams { Query = "https://www.decathlon.com" }),
            ["shopify_collections"] = () => _client.ShopifyCollectionsAsync(new ShopifyCollectionsParams { Query = "https://www.decathlon.com" }),
            ["shopify_product"] = () => _client.ShopifyProductAsync(new ShopifyProductParams { Query = "https://www.decathlon.com/products/simond-backpacking-sleeping-bag-mt500-41-f-synthetic-346446" }),
            ["si_article"] = () => _client.SiArticleAsync(new SiArticleParams { Query = "https://www.si.com/college-football/2026-cfp-expert-predictions-every-matchup-in-bracket" }),
            ["si_search"] = () => _client.SiSearchAsync(new SiSearchParams()),
            ["similarweb_domain"] = () => _client.SimilarwebDomainAsync(new SimilarwebDomainParams { Query = "google.com" }),
            ["similarweb_search"] = () => _client.SimilarwebSearchAsync(new SimilarwebSearchParams { Query = "google.com" }),
            ["skruvat_product"] = () => _client.SkruvatProductAsync(new SkruvatProductParams { Query = "https://www.skruvat.se/reservdelar/filter-service/oljefilter/oljefilter-p1183559" }),
            ["skruvat_search"] = () => _client.SkruvatSearchAsync(new SkruvatSearchParams { Query = "oljefilter" }),
            ["slate_article"] = () => _client.SlateArticleAsync(new SlateArticleParams { Query = "https://slate.com/life/2026/12/sex-gay-male-husband-grindr-bdsm-dom-sub.html" }),
            ["slate_search"] = () => _client.SlateSearchAsync(new SlateSearchParams()),
            ["smh_article"] = () => _client.SmhArticleAsync(new SmhArticleParams { Query = "https://www.smh.com.au/politics/federal/rabbi-says-bondi-hanukkah-event-has-global-significance-as-crowds-gather-20261206-p61k65.html" }),
            ["smh_search"] = () => _client.SmhSearchAsync(new SmhSearchParams()),
            ["snapeda_product"] = () => _client.SnapedaProductAsync(new SnapedaProductParams { Query = "CYPD3175-24LQXQ/Cypress Semiconductor" }),
            ["snapeda_search"] = () => _client.SnapedaSearchAsync(new SnapedaSearchParams { Query = "USB Type C" }),
            ["spiegel_article"] = () => _client.SpiegelArticleAsync(new SpiegelArticleParams { Query = "https://www.spiegel.de/ausland/polen-drei-jahrzehnte-dauerboom-frueher-osten-heute-westen-a-704b1cd4-fa78-40e1-bab5-e1d8acd855c7" }),
            ["spiegel_search"] = () => _client.SpiegelSearchAsync(new SpiegelSearchParams()),
            ["stadiumgoods_product"] = () => _client.StadiumgoodsProductAsync(new StadiumgoodsProductParams { Query = "test" }),
            ["starbucks_menu"] = () => _client.StarbucksMenuAsync(new StarbucksMenuParams()),
            ["starbucks_product"] = () => _client.StarbucksProductAsync(new StarbucksProductParams { Query = "418/hot" }),
            ["starbucks_search"] = () => _client.StarbucksSearchAsync(new StarbucksSearchParams()),
            ["statnews_article"] = () => _client.StatnewsArticleAsync(new StatnewsArticleParams { Query = "https://www.statnews.com/2026/12/04/school-vaccine-exemptions-supreme-court-rejects-vaccine-mandate-challenge/" }),
            ["statnews_search"] = () => _client.StatnewsSearchAsync(new StatnewsSearchParams()),
            ["stats"] = () => _client.StatsAsync(new StatsParams()),
            ["steam_product"] = () => _client.SteamProductAsync(new SteamProductParams { Query = "test" }),
            ["steam_search"] = () => _client.SteamSearchAsync(new SteamSearchParams { Query = "test" }),
            ["stockx_product"] = () => _client.StockxProductAsync(new StockxProductParams { Query = "nike-air-max-1-travis-scott-wheat" }),
            ["stockx_search"] = () => _client.StockxSearchAsync(new StockxSearchParams { Query = "Air Jordan Retro" }),
            ["stockx_trends"] = () => _client.StockxTrendsAsync(new StockxTrendsParams { Query = "sneakers" }),
            ["straitstimes_article"] = () => _client.StraitstimesArticleAsync(new StraitstimesArticleParams { Query = "https://www.straitstimes.com/singapore/singapore-and-oman-upgrade-mutual-diplomatic-representation" }),
            ["straitstimes_search"] = () => _client.StraitstimesSearchAsync(new StraitstimesSearchParams()),
            ["stubhub_event"] = () => _client.StubhubEventAsync(new StubhubEventParams { Query = "test" }),
            ["stubhub_search"] = () => _client.StubhubSearchAsync(new StubhubSearchParams { Query = "nba" }),
            ["subito_ad"] = () => _client.SubitoAdAsync(new SubitoAdParams { Query = "https://www.subito.it/telefonia/iphone-6s-trento-671714560.htm" }),
            ["subito_search"] = () => _client.SubitoSearchAsync(new SubitoSearchParams { Query = "iphone" }),
            ["supplychaindive_article"] = () => _client.SupplychaindiveArticleAsync(new SupplychaindiveArticleParams { Query = "https://www.supplychaindive.com/news/shippers-aim-to-scale-transport-provider-networks-in-2027/876180/" }),
            ["supplychaindive_search"] = () => _client.SupplychaindiveSearchAsync(new SupplychaindiveSearchParams()),
            ["taaft_search"] = () => _client.TaaftSearchAsync(new TaaftSearchParams { Query = "writing" }),
            ["taaft_tool"] = () => _client.TaaftToolAsync(new TaaftToolParams { Query = "https://theresanaiforthat.com/ai/chatgpt/" }),
            ["target_product"] = () => _client.TargetProductAsync(new TargetProductParams { Query = "17457624" }),
            ["target_search"] = () => _client.TargetSearchAsync(new TargetSearchParams { Query = "shampoo" }),
            ["tdlr_license"] = () => _client.TdlrLicenseAsync(new TdlrLicenseParams { Query = "test" }),
            ["tdlr_search"] = () => _client.TdlrSearchAsync(new TdlrSearchParams()),
            ["techcrunch_article"] = () => _client.TechcrunchArticleAsync(new TechcrunchArticleParams { Query = "https://techcrunch.com/2026/12/05/openai-and-anthropic-say-newfound-cryptography-vulnerabilities-arent-an-immediate-threat/" }),
            ["techcrunch_search"] = () => _client.TechcrunchSearchAsync(new TechcrunchSearchParams()),
            ["ted_notice"] = () => _client.TedNoticeAsync(new TedNoticeParams { Query = "30-2026" }),
            ["ted_search"] = () => _client.TedSearchAsync(new TedSearchParams()),
            ["thalia_product"] = () => _client.ThaliaProductAsync(new ThaliaProductParams { Query = "A1074644377" }),
            ["thalia_search"] = () => _client.ThaliaSearchAsync(new ThaliaSearchParams { Query = "Harry Potter" }),
            ["thansen_product"] = () => _client.ThansenProductAsync(new ThansenProductParams { Query = "https://www.thansen.dk/bil/reservedele/oliefilter/oliefilter/n-241938308/pn-241184421" }),
            ["thansen_search"] = () => _client.ThansenSearchAsync(new ThansenSearchParams { Query = "oliefilter" }),
            ["theconversation_article"] = () => _client.TheconversationArticleAsync(new TheconversationArticleParams { Query = "https://theconversation.com/augmenter-le-nombre-de-satellites-en-orbite-suffit-il-a-ameliorer-nos-connexions-295991" }),
            ["theconversation_search"] = () => _client.TheconversationSearchAsync(new TheconversationSearchParams()),
            ["thediplomat_article"] = () => _client.ThediplomatArticleAsync(new ThediplomatArticleParams { Query = "https://thediplomat.com/2026/12/what-australians-think-about-china-and-the-us/" }),
            ["thediplomat_search"] = () => _client.ThediplomatSearchAsync(new ThediplomatSearchParams()),
            ["thefork_restaurant"] = () => _client.TheforkRestaurantAsync(new TheforkRestaurantParams { Query = "https://www.thefork.fr/restaurant/salamboo-amilkar-r10892#date=2026-12-15&rankedBy=SEARCH_ENGINE" }),
            ["thefork_search"] = () => _client.TheforkSearchAsync(new TheforkSearchParams { Query = "https://www.thefork.fr/search?cityId=529135&date=2026-12-15&hour=660&partySize=8&timezone=Europe%2FParis" }),
            ["theguardian_article"] = () => _client.TheguardianArticleAsync(new TheguardianArticleParams { Query = "https://www.theguardian.com/world/2026/dec/05/russian-drones-target-people-gathering-round-christmas-tree-in-zaporizhzhia" }),
            ["theguardian_search"] = () => _client.TheguardianSearchAsync(new TheguardianSearchParams()),
            ["thehackernews_article"] = () => _client.ThehackernewsArticleAsync(new ThehackernewsArticleParams { Query = "https://thehackernews.com/2026/12/patchwork-hackers-target-123.html" }),
            ["thehackernews_search"] = () => _client.ThehackernewsSearchAsync(new ThehackernewsSearchParams()),
            ["thehill_article"] = () => _client.ThehillArticleAsync(new ThehillArticleParams { Query = "https://thehill.com/homenews/administration/6260680-rubio-quietly-aligns-with-china-hawks-as-nvidia-scandal-splits-trump-world/" }),
            ["thehill_search"] = () => _client.ThehillSearchAsync(new ThehillSearchParams()),
            ["thehindu_article"] = () => _client.ThehinduArticleAsync(new ThehinduArticleParams { Query = "https://www.thehindu.com/infographics/2026-12-03/disability-questions-in-indian-census-history-rpwd-act/index.html" }),
            ["thehindu_search"] = () => _client.ThehinduSearchAsync(new ThehinduSearchParams()),
            ["theintercept_article"] = () => _client.TheinterceptArticleAsync(new TheinterceptArticleParams { Query = "https://theintercept.com/2026/12/06/secret-grand-jury-fergie-chambers-gaza/" }),
            ["theintercept_search"] = () => _client.TheinterceptSearchAsync(new TheinterceptSearchParams()),
            ["therealdeal_article"] = () => _client.TherealdealArticleAsync(new TherealdealArticleParams { Query = "https://therealdeal.com/national/2026/12/05/housing-notes-your-mortgage-rate-has-a-hyperscaler-problem/" }),
            ["therealdeal_search"] = () => _client.TherealdealSearchAsync(new TherealdealSearchParams()),
            ["therecord_article"] = () => _client.TherecordArticleAsync(new TherecordArticleParams { Query = "https://therecord.media/news/influence-operations" }),
            ["therecord_search"] = () => _client.TherecordSearchAsync(new TherecordSearchParams()),
            ["theverge_article"] = () => _client.ThevergeArticleAsync(new ThevergeArticleParams { Query = "https://www.theverge.com/tech/1050996/framework-laptop-12-fedora-linux-intel-wildcat-lake-8gb-review" }),
            ["theverge_search"] = () => _client.ThevergeSearchAsync(new ThevergeSearchParams()),
            ["thomasnet_company"] = () => _client.ThomasnetCompanyAsync(new ThomasnetCompanyParams { Query = "https://www.thomasnet.com/company/zepole-supply-co-20088400/profile" }),
            ["thomasnet_search"] = () => _client.ThomasnetSearchAsync(new ThomasnetSearchParams { Query = "https://www.thomasnet.com/suppliers/search?searchterm=Table+Forks" }),
            ["ticketmaster_event"] = () => _client.TicketmasterEventAsync(new TicketmasterEventParams { Query = "test" }),
            ["ticketmaster_search"] = () => _client.TicketmasterSearchAsync(new TicketmasterSearchParams { Query = "jazz" }),
            ["tiktok_post_info"] = () => _client.TiktokPostInfoAsync(new TiktokPostInfoParams { Query = "https://www.tiktok.com/@oddanimalspecimens/video/7198206283571285294" }),
            ["tiktok_user_info"] = () => _client.TiktokUserInfoAsync(new TiktokUserInfoParams { Query = "oddanimalspecimens" }),
            ["tiktoktopads_ad"] = () => _client.TiktoktopadsAdAsync(new TiktoktopadsAdParams { Query = "https://ads.tiktok.com/business/creativecenter/topads/7686267188656750612/pc/en?period=30" }),
            ["tiktoktopads_search"] = () => _client.TiktoktopadsSearchAsync(new TiktoktopadsSearchParams()),
            ["time_article"] = () => _client.TimeArticleAsync(new TimeArticleParams { Query = "https://time.com/article/2026/12/06/chuck-schumer-to-retire-in-2028-after-nearly-five-decades-in-congress/" }),
            ["time_search"] = () => _client.TimeSearchAsync(new TimeSearchParams()),
            ["timesofindia_article"] = () => _client.TimesofindiaArticleAsync(new TimesofindiaArticleParams { Query = "https://timesofindia.indiatimes.com" }),
            ["timesofindia_search"] = () => _client.TimesofindiaSearchAsync(new TimesofindiaSearchParams()),
            ["tinylaunch_product"] = () => _client.TinylaunchProductAsync(new TinylaunchProductParams { Query = "35667-demoly" }),
            ["tinylaunch_search"] = () => _client.TinylaunchSearchAsync(new TinylaunchSearchParams { Query = "https://tinylaunch.com/" }),
            ["tori_ad"] = () => _client.ToriAdAsync(new ToriAdParams { Query = "https://www.tori.fi/recommerce/forsale/item/48144933" }),
            ["tori_search"] = () => _client.ToriSearchAsync(new ToriSearchParams { Query = "pyora" }),
            ["tradeaplane_listing"] = () => _client.TradeaplaneListingAsync(new TradeaplaneListingParams { Query = "https://www.trade-a-plane.com/search?category_level1=Piston+Engine&make=ROLLS+ROYCE&model=PACKARD+V-1650&listing_id=2419556&s-type=engine" }),
            ["tradeaplane_search"] = () => _client.TradeaplaneSearchAsync(new TradeaplaneSearchParams { Query = "rol" }),
            ["tradera_ad"] = () => _client.TraderaAdAsync(new TraderaAdParams { Query = "https://www.tradera.com/item/340775/763632389/fonsterlampa-taklampa-med-dekorativ-led-lampa-och-massingsfargad-sockel" }),
            ["tradera_search"] = () => _client.TraderaSearchAsync(new TraderaSearchParams { Query = "lampa" }),
            ["trustpilot_company_info"] = () => _client.TrustpilotCompanyInfoAsync(new TrustpilotCompanyInfoParams { Query = "https://www.trustpilot.com/review/nordvpn.com" }),
            ["tutti_ad"] = () => _client.TuttiAdAsync(new TuttiAdParams { Query = "https://www.tutti.ch/de/vi/84727304" }),
            ["tutti_search"] = () => _client.TuttiSearchAsync(new TuttiSearchParams { Query = "https://www.tutti.ch/de/q/e-bike-velos/Ak6ZFLUJpa2WoYmljeWNsZXOUwMDAwA" }),
            ["tweedehands_ad"] = () => _client.TweedehandsAdAsync(new TweedehandsAdParams { Query = "https://www.2dehands.be/v/fietsen-en-brommers/fietsen-heren-herenfietsen/a168270333-mechanische-fiets-stevens-esprit-56" }),
            ["tweedehands_search"] = () => _client.TweedehandsSearchAsync(new TweedehandsSearchParams { Query = "fiets" }),
            ["uneed_alternatives"] = () => _client.UneedAlternativesAsync(new UneedAlternativesParams { Query = "https://www.uneed.best/alternatives/product-hunt" }),
            ["uneed_product"] = () => _client.UneedProductAsync(new UneedProductParams { Query = "https://www.uneed.best/tool/clipory" }),
            ["uneed_search"] = () => _client.UneedSearchAsync(new UneedSearchParams { Query = "https://www.uneed.best/" }),
            ["uniqlo_product"] = () => _client.UniqloProductAsync(new UniqloProductParams { Query = "test" }),
            ["untappd_beer"] = () => _client.UntappdBeerAsync(new UntappdBeerParams { Query = "4509" }),
            ["untappd_search"] = () => _client.UntappdSearchAsync(new UntappdSearchParams { Query = "ipa" }),
            ["upwork_freelancer"] = () => _client.UpworkFreelancerAsync(new UpworkFreelancerParams { Query = "~0123456789abcdef01" }),
            ["upwork_jobs"] = () => _client.UpworkJobsAsync(new UpworkJobsParams { Query = "api-development" }),
            ["upwork_services"] = () => _client.UpworkServicesAsync(new UpworkServicesParams { Query = "mobile-apps" }),
            ["upwork_services_info"] = () => _client.UpworkServicesInfoAsync(new UpworkServicesInfoParams { Query = "https://www.upwork.com/services/product/development-it-mobile-app-developer-android-ios-flutter-application-hybrid-apps-1403673770703212544" }),
            ["usage"] = () => _client.UsageAsync(),
            ["usaspending_award"] = () => _client.UsaspendingAwardAsync(new UsaspendingAwardParams { Query = "CONT_AWD_GSFC0198106DNAS526555_8000_-NONE-_-NONE-." }),
            ["usaspending_search"] = () => _client.UsaspendingSearchAsync(new UsaspendingSearchParams { Query = "software. An award URL returns 400." }),
            ["usatoday_article"] = () => _client.UsatodayArticleAsync(new UsatodayArticleParams { Query = "https://www.usatoday.com/story/news/nation/2026/12/06/nolan-wells-death-investigation-update/92940218007/" }),
            ["usatoday_search"] = () => _client.UsatodaySearchAsync(new UsatodaySearchParams()),
            ["utilitydive_article"] = () => _client.UtilitydiveArticleAsync(new UtilitydiveArticleParams { Query = "https://www.utilitydive.com/news/2026-q3-roundup-utilities-seek-to-reassure-investors-amid-election-fallout/875726/" }),
            ["utilitydive_search"] = () => _client.UtilitydiveSearchAsync(new UtilitydiveSearchParams()),
            ["v_20minutes_article"] = () => _client.V20minutesArticleAsync(new V20minutesArticleParams { Query = "https://programme-tv.20minutes.fr/programmes/2026-12-06-france-5-1786065380/" }),
            ["v_20minutes_search"] = () => _client.V20minutesSearchAsync(new V20minutesSearchParams()),
            ["variety_article"] = () => _client.VarietyArticleAsync(new VarietyArticleParams { Query = "https://variety.com/2026/tv/news/snl-amanda-seyfried-mean-girls-elizabeth-holmes-mamma-mia-1236966990/" }),
            ["variety_search"] = () => _client.VarietySearchAsync(new VarietySearchParams()),
            ["verkkokauppa_product"] = () => _client.VerkkokauppaProductAsync(new VerkkokauppaProductParams { Query = "https://www.verkkokauppa.com/fi/product/986497/Sony-WH-1000XM6-vastamelukuulokkeet-musta" }),
            ["verkkokauppa_search"] = () => _client.VerkkokauppaSearchAsync(new VerkkokauppaSearchParams { Query = "sony" }),
            ["vestiairecollective_product"] = () => _client.VestiairecollectiveProductAsync(new VestiairecollectiveProductParams { Query = "https://www.vestiairecollective.com/vetements-femme/vestes/chanel/vesteblouson-chanel-la-petite-veste-noire-en-tweed-rose-73024488.shtml" }),
            ["vestiairecollective_search"] = () => _client.VestiairecollectiveSearchAsync(new VestiairecollectiveSearchParams { Query = "chanel" }),
            ["vg247_article"] = () => _client.Vg247ArticleAsync(new Vg247ArticleParams { Query = "https://www.vg247.com/ea-sports-fc-26-wonderkids-best-young-players" }),
            ["vg247_search"] = () => _client.Vg247SearchAsync(new Vg247SearchParams()),
            ["vikingcruises_search"] = () => _client.VikingcruisesSearchAsync(new VikingcruisesSearchParams { Query = "Europe" }),
            ["vinted_item"] = () => _client.VintedItemAsync(new VintedItemParams { Query = "https://www.vinted.com/items/9437210920-purple-prom-dress" }),
            ["vinted_search"] = () => _client.VintedSearchAsync(new VintedSearchParams { Query = "nike" }),
            ["vinted_user_info"] = () => _client.VintedUserInfoAsync(new VintedUserInfoParams { Query = "https://www.vinted.fr/member/123456789-username" }),
            ["virginvoyages_sailing"] = () => _client.VirginvoyagesSailingAsync(new VirginvoyagesSailingParams { Query = "4NKW" }),
            ["virginvoyages_search"] = () => _client.VirginvoyagesSearchAsync(new VirginvoyagesSearchParams()),
            ["vivanuncios_ad"] = () => _client.VivanunciosAdAsync(new VivanunciosAdParams { Query = "https://www.vivanuncios.com.mx/a-venta-casa-en-condominio/condominio-fuentes-del-lago/casa-en-condominio-en-condominio-fuentes-del-lago/151361871" }),
            ["vivanuncios_search"] = () => _client.VivanunciosSearchAsync(new VivanunciosSearchParams { Query = "https://www.vivanuncios.com.mx/s-venta-inmuebles/aguascalientes/v1c1097l1000p1" }),
            ["vivareal_property"] = () => _client.VivarealPropertyAsync(new VivarealPropertyParams { Query = "https://www.vivareal.com.br/imovel/apartamento-3-quartos-brooklin-zona-sul-sao-paulo-com-garagem-186m2-venda-RS3710000-id-2776423622/" }),
            ["vivareal_search"] = () => _client.VivarealSearchAsync(new VivarealSearchParams { Query = "São Paulo" }),
            ["vox_article"] = () => _client.VoxArticleAsync(new VoxArticleParams { Query = "https://www.vox.com/future-perfect/512970/ai-recursive-self-improvement-extinction" }),
            ["vox_search"] = () => _client.VoxSearchAsync(new VoxSearchParams()),
            ["wallapop_ad"] = () => _client.WallapopAdAsync(new WallapopAdParams { Query = "https://es.wallapop.com/item/apple-iphone-16-pro-256gb-titanio-natural-6-3-ios-1329582820" }),
            ["wallapop_search"] = () => _client.WallapopSearchAsync(new WallapopSearchParams { Query = "iphone" }),
            ["walmart_product"] = () => _client.WalmartProductAsync(new WalmartProductParams { Query = "138762768" }),
            ["walmart_reviews"] = () => _client.WalmartReviewsAsync(new WalmartReviewsParams { Query = "138762768" }),
            ["walmart_search"] = () => _client.WalmartSearchAsync(new WalmartSearchParams { Query = "bread" }),
            ["walmart_seller"] = () => _client.WalmartSellerAsync(new WalmartSellerParams { Query = "11271" }),
            ["walmart_suggest"] = () => _client.WalmartSuggestAsync(new WalmartSuggestParams { Query = "apples" }),
            ["warontherocks_article"] = () => _client.WarontherocksArticleAsync(new WarontherocksArticleParams { Query = "https://warontherocks.com/the-missing-evidence-behind-hegseths-war-college-reforms/" }),
            ["warontherocks_search"] = () => _client.WarontherocksSearchAsync(new WarontherocksSearchParams()),
            ["washingtonpost_article"] = () => _client.WashingtonpostArticleAsync(new WashingtonpostArticleParams { Query = "https://www.washingtonpost.com/politics/2026/12/06/schumer-says-he-will-not-seek-re-election-2028/" }),
            ["washingtonpost_search"] = () => _client.WashingtonpostSearchAsync(new WashingtonpostSearchParams()),
            ["website_antibot"] = () => _client.WebsiteAntibotAsync(new WebsiteAntibotParams { Query = "https://www.example.com" }),
            ["website_crawler"] = () => _client.WebsiteCrawlerAsync(new WebsiteCrawlerParams { Query = "https://example.com" }),
            ["website_email_phone_extractor"] = () => _client.WebsiteEmailPhoneExtractorAsync(new WebsiteEmailPhoneExtractorParams { Query = "https://www.hexa.cc" }),
            ["website_rendering"] = () => _client.WebsiteRenderingAsync(new WebsiteRenderingParams { Query = "https://example.com" }),
            ["website_screenshot"] = () => _client.WebsiteScreenshotAsync(new WebsiteScreenshotParams { Url = "https://www.amazon.com/s?k=pokemon" }),
            ["website_technology"] = () => _client.WebsiteTechnologyAsync(new WebsiteTechnologyParams { Query = "https://example.com" }),
            ["website_webunlocker"] = () => _client.WebsiteWebunlockerAsync(new WebsiteWebunlockerParams { Query = "https://www.norauto.fr/t/pneu/w-185-h-55-r-14/ete-s/80-l-h-q.html" }),
            ["weibo_post_info"] = () => _client.WeiboPostInfoAsync(new WeiboPostInfoParams { Query = "test" }),
            ["weibo_search"] = () => _client.WeiboSearchAsync(new WeiboSearchParams { Query = "test" }),
            ["welcometothejungle_company"] = () => _client.WelcometothejungleCompanyAsync(new WelcometothejungleCompanyParams { Query = "alan" }),
            ["welcometothejungle_search"] = () => _client.WelcometothejungleSearchAsync(new WelcometothejungleSearchParams { Query = "python" }),
            ["wellfound_company_info"] = () => _client.WellfoundCompanyInfoAsync(new WellfoundCompanyInfoParams { Query = "https://wellfound.com/company/dataiku" }),
            ["whatnot_product"] = () => _client.WhatnotProductAsync(new WhatnotProductParams { Query = "https://www.whatnot.com/listing/TGlzdGluZ05vZGU6MjcxNjExNzgxMQ==" }),
            ["whatnot_search"] = () => _client.WhatnotSearchAsync(new WhatnotSearchParams { Query = "pokemon" }),
            ["willhaben_ad"] = () => _client.WillhabenAdAsync(new WillhabenAdParams { Query = "https://www.willhaben.at/iad/kaufen-und-verkaufen/d/fahrrad-28zoll-fahrrad-city-bike-950021218/" }),
            ["willhaben_search"] = () => _client.WillhabenSearchAsync(new WillhabenSearchParams { Query = "fahrrad" }),
            ["worten_product"] = () => _client.WortenProductAsync(new WortenProductParams { Query = "https://www.worten.pt/produtos/protetor-solar-rosto-antimanchas-com-cor-solare-mrkean-5600954015041" }),
            ["worten_search"] = () => _client.WortenSearchAsync(new WortenSearchParams { Query = "protetor solar rosto" }),
            ["x_post_info"] = () => _client.XPostInfoAsync(new XPostInfoParams { Query = "https://x.com/example-user/status/0000000000000000001" }),
            ["x_profile_info"] = () => _client.XProfileInfoAsync(new XProfileInfoParams { Query = "elonmusk" }),
            ["yahoo_search"] = () => _client.YahooSearchAsync(new YahooSearchParams { Query = "test" }),
            ["yahoofinance_article"] = () => _client.YahoofinanceArticleAsync(new YahoofinanceArticleParams { Query = "https://finance.yahoo.com/technology/article/cyberattacks-and-outages-here-are-all-of-the-major-national-disruptions-in-november-181143019.html" }),
            ["yahoofinance_search"] = () => _client.YahoofinanceSearchAsync(new YahoofinanceSearchParams()),
            ["yahoosports_article"] = () => _client.YahoosportsArticleAsync(new YahoosportsArticleParams { Query = "https://sports.yahoo.com/mlb/article/dusty-baker-bruce-bochy-elected-to-baseball-hall-of-fame-by-contemporary-era-committee-012742945.html" }),
            ["yahoosports_search"] = () => _client.YahoosportsSearchAsync(new YahoosportsSearchParams()),
            ["yellowpages_business"] = () => _client.YellowpagesBusinessAsync(new YellowpagesBusinessParams { Query = "https://www.yellowpages.com/los-angeles-ca/mip/anawalt-lumber-13945594?lid=1002108313121" }),
            ["yellowpages_search"] = () => _client.YellowpagesSearchAsync(new YellowpagesSearchParams { Query = "https://www.yellowpages.com/los-angeles-ca/plumbers" }),
            ["yelp_business"] = () => _client.YelpBusinessAsync(new YelpBusinessParams { Query = "https://www.yelp.com/biz/novela-san-francisco-2" }),
            ["yelp_reviews"] = () => _client.YelpReviewsAsync(new YelpReviewsParams { Query = "cX5dOMkwZ5rqWbeIJpw_Ig" }),
            ["yelp_search"] = () => _client.YelpSearchAsync(new YelpSearchParams { Query = "https://www.yelp.com/search?find_desc=Cocktail+Bars&find_loc=San+Francisco%2C+CA" }),
            ["zalando_product"] = () => _client.ZalandoProductAsync(new ZalandoProductParams { Query = "test" }),
            ["zalando_search"] = () => _client.ZalandoSearchAsync(new ZalandoSearchParams { Query = "test" }),
            ["zapimoveis_ad"] = () => _client.ZapimoveisAdAsync(new ZapimoveisAdParams { Query = "https://www.zapimoveis.com.br/imovel/venda-apartamento-3-quartos-mobiliado-jardim-paulista-zona-sul-sao-paulo-sp-170m2-id-2912096343/" }),
            ["zapimoveis_search"] = () => _client.ZapimoveisSearchAsync(new ZapimoveisSearchParams { Query = "São Paulo" }),
            ["zazzle_product"] = () => _client.ZazzleProductAsync(new ZazzleProductParams { Query = "https://www.zazzle.com/branded_logo_two_tone_coffee_mug-256528848440338952." }),
            ["zazzle_search"] = () => _client.ZazzleSearchAsync(new ZazzleSearchParams { Query = "coffee mug. A product URL returns 400." }),
            ["zillow_property"] = () => _client.ZillowPropertyAsync(new ZillowPropertyParams { Query = "https://www.zillow.com/homedetails/20-Kyle-Ct-Staten-Island-NY-10312/32361983_zpid/" }),
            ["zillow_search"] = () => _client.ZillowSearchAsync(new ZillowSearchParams { Query = "https://www.zillow.com/staten-island-ny/" }),
            ["zonaprop_property"] = () => _client.ZonapropPropertyAsync(new ZonapropPropertyParams { Query = "https://www.zonaprop.com.ar/propiedades/clasificado/veclapin-venta-departamento-2-ambientes-villa-crespo-59096735.html" }),
            ["zonaprop_search"] = () => _client.ZonapropSearchAsync(new ZonapropSearchParams { Query = "capital federal" }),
            ["zoopla_property"] = () => _client.ZooplaPropertyAsync(new ZooplaPropertyParams { Query = "https://www.zoopla.co.uk/to-rent/details/73119609/" }),
            ["zoopla_search"] = () => _client.ZooplaSearchAsync(new ZooplaSearchParams { Query = "https://www.zoopla.co.uk/for-sale/property/manchester/" }),
            ["zooplus_product"] = () => _client.ZooplusProductAsync(new ZooplusProductParams { Query = "705321" }),
            ["zooplus_search"] = () => _client.ZooplusSearchAsync(new ZooplusSearchParams { Query = "croquettes" }),
            ["zoro_product"] = () => _client.ZoroProductAsync(new ZoroProductParams { Query = "https://www.zoro.com/3m-safety-glasses-securefit-200-series-scotchgard-anti-fog-frameless-blue-temples-clear-lens-sf201sgaf-blu/i/G1937045/" }),
            ["zoro_search"] = () => _client.ZoroSearchAsync(new ZoroSearchParams { Query = "safety glasses" }),
        };
        foreach (var (name, endpoint) in Endpoints.All)
        {
            await calls[name]();
            var request = _handler.Requests[^1].Request;
            Assert.Equal("https://api.piloterr.com" + endpoint.Path.Replace("{id}", "test"), request.RequestUri!.GetLeftPart(UriPartial.Path));
            Assert.Equal(endpoint.Methods[0], request.Method.Method);
        }
        Assert.Equal(Endpoints.All.Count, calls.Count);
    }

    [Fact]
    public async Task BinaryResponse()
    {
        _handler.Responder = _ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(new byte[] { 0x89, 0x50, 0x4E, 0x47 }) { Headers = { { "Content-Type", "image/png" } } },
        };
        var response = await _client.RequestAsync("GET", "/v1/anything");
        Assert.False(response.IsJson);
        Assert.Equal(4, response.Bytes.Length);
        Assert.Equal("image/png", response.ContentType);
    }

    [Fact]
    public async Task NonJsonSuccessForJsonOperation()
    {
        _handler.Responder = _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html>", Encoding.UTF8, "text/html") };
        await Assert.ThrowsAsync<PiloterrResponseDecodingException>(() => _client.AmazonProductAsync(new AmazonProductParams { Query = "B09DFCB66S" }));
    }

    [Fact]
    public async Task ApiError()
    {
        _handler.Responder = _ => Json(401, "{\"error\":\"Invalid API Key\"}");
        var error = await Assert.ThrowsAsync<PiloterrApiException>(() => _client.RequestAsync("GET", "/v1/usage"));
        Assert.Equal(401, error.StatusCode);
        Assert.Equal("Invalid API Key", error.Message);
        Assert.Equal("Invalid API Key", error.ResponseBody!.Value.GetProperty("error").GetString());
    }

    [Fact]
    public async Task NonJsonErrorBody()
    {
        _handler.Responder = _ => new HttpResponseMessage(HttpStatusCode.BadGateway) { Content = new StringContent("Bad gateway") };
        var error = await Assert.ThrowsAsync<PiloterrApiException>(
            () => _client.RequestAsync("GET", "/v1/usage", null, new RequestOptions { MaxRetries = 0 }));
        Assert.Equal(502, error.StatusCode);
        Assert.Equal("Bad gateway", Encoding.UTF8.GetString(error.RawResponse.Body));
    }

    [Fact]
    public async Task TransportError()
    {
        _handler.Responder = _ => throw new HttpRequestException("network down");
        await Assert.ThrowsAsync<PiloterrTransportException>(() => _client.RequestAsync("GET", "/v1/usage"));
    }

    [Fact]
    public async Task DeserializesIntoTypes()
    {
        _handler.Responder = _ => Json(200, "{\"value\":42}");
        var response = await _client.RequestAsync("GET", "/v1/usage");
        Assert.Equal(42, response.Deserialize<Payload>()!.Value);
    }

    private sealed record Payload(int Value);

    [Fact]
    public async Task RetriesThenSucceeds()
    {
        var calls = 0;
        _handler.Responder = _ =>
        {
            calls++;
            if (calls == 1)
            {
                throw new HttpRequestException("reset");
            }
            if (calls == 2)
            {
                var busy = Json(429, "{}");
                busy.Headers.TryAddWithoutValidation("Retry-After", "0");
                return busy;
            }
            return calls == 3 ? Json(503, "{}") : Json(200, "{}");
        };
        var response = await _client.RequestAsync("GET", "/v1/usage");
        Assert.True(response.IsJson);
        Assert.Equal(4, calls);
    }

    [Fact]
    public async Task RetryLimitsAndClientErrors()
    {
        using var limited = new PiloterrClient(new PiloterrClientOptions
        {
            ApiKey = "k",
            HttpClient = new HttpClient(_handler),
            MaxRetries = 2,
            RetryDelay = TimeSpan.FromMilliseconds(1),
        });
        _handler.Responder = _ => Json(503, "{}");
        await Assert.ThrowsAsync<PiloterrApiException>(() => limited.RequestAsync("GET", "/v1/usage"));
        Assert.Equal(3, _handler.Requests.Count);
        _handler.Responder = _ => Json(402, "{}");
        await Assert.ThrowsAsync<PiloterrApiException>(() => limited.RequestAsync("GET", "/v1/usage"));
        Assert.Equal(4, _handler.Requests.Count);
        _handler.Responder = _ => Json(500, "{}");
        await Assert.ThrowsAsync<PiloterrApiException>(
            () => limited.RequestAsync("GET", "/v1/usage", null, new RequestOptions { MaxRetries = 0 }));
        Assert.Equal(5, _handler.Requests.Count);
    }

    [Theory]
    [InlineData("Rate limit exceeded: You've exceeded the rate limit on your subscription", 2)]
    [InlineData("Rate limit exceeded for the API key: quota daily", 1)]
    [InlineData("Invalid API Key", 1)]
    public async Task RateLimitsAreRetriedButNotQuotas(string message, int expectedCalls)
    {
        var calls = 0;
        _handler.Responder = _ => ++calls == 1 ? Json(401, JsonSerializer.Serialize(new { error = message })) : Json(200, "{}");
        try
        {
            await _client.RequestAsync("GET", "/v1/usage");
        }
        catch (PiloterrApiException)
        {
        }
        Assert.Equal(expectedCalls, calls);
    }

    [Fact]
    public async Task AcceptsGlobalParameters()
    {
        await _client.AmazonProductAsync(new AmazonProductParams { Query = "B09DFCB66S", Fields = "a,b.c", IsAsync = true, SoftFail = false });
        var query = _handler.Requests[0].Request.RequestUri!.Query;
        Assert.Contains("fields=a%2Cb.c", query);
        Assert.Contains("is_async=true", query);
        Assert.Contains("soft_fail=false", query);
    }

    [Fact]
    public async Task BatchKeepsOrderAndIsolatesFailures()
    {
        var running = 0;
        var peak = 0;
        var results = await _client.BatchAsync(Enumerable.Range(1, 6), async (n, ct) =>
        {
            var now = Interlocked.Increment(ref running);
            InterlockedMax(ref peak, now);
            await Task.Delay(5, ct);
            Interlocked.Decrement(ref running);
            if (n == 4)
            {
                throw new InvalidOperationException("boom");
            }
            return n * 10;
        }, concurrency: 2);
        Assert.Equal(2, peak);
        Assert.Equal(6, results.Count);
        Assert.False(results[3].Ok);
        Assert.Equal(60, results[5].Value);
        Assert.Equal(3, results[3].Index);
    }

    private static void InterlockedMax(ref int target, int value)
    {
        int current;
        while ((current = Volatile.Read(ref target)) < value && Interlocked.CompareExchange(ref target, value, current) != current)
        {
        }
    }

    [Fact]
    public async Task WaitForJob()
    {
        var statuses = new Queue<string>(new[] { "Queued", "Running", "CompletedJob" });
        _handler.Responder = _ => Json(200, "{\"status\":\"" + statuses.Dequeue() + "\",\"progress\":50}");
        var seen = 0;
        var job = await _client.WaitForJobAsync("abc", TimeSpan.FromMilliseconds(1), TimeSpan.FromMinutes(1), _ => seen++);
        Assert.Equal("CompletedJob", job.Json.GetProperty("status").GetString());
        Assert.Equal(3, _handler.Requests.Count);
        Assert.Equal("/v1/jobs/abc", _handler.Requests[0].Request.RequestUri!.AbsolutePath);
        Assert.Equal(3, seen);
    }

    [Fact]
    public async Task WaitForJobTimesOut()
    {
        _handler.Responder = _ => Json(200, "{\"status\":\"Running\"}");
        await Assert.ThrowsAsync<PiloterrJobTimeoutException>(
            () => _client.WaitForJobAsync("abc", TimeSpan.FromMilliseconds(10), TimeSpan.FromMilliseconds(1)));
    }
}
