# Piloterr .NET SDK

The official .NET SDK for the [Piloterr](https://www.piloterr.com) web scraping API.

Scrape 300+ websites (Amazon, LinkedIn, Google, Zillow, Crunchbase…) as structured JSON with one API.

The SDK exposes **897 typed async methods**, one per documented endpoint (with `required` properties checked at compile time), plus a generic `RequestAsync`.

## Requirements

- .NET 8 or newer

## Installation

```sh
dotnet add package Piloterr
```

## Get your API key

[Sign up for Piloterr](https://app.piloterr.com/register) or sign in, then copy your API key from the [dashboard](https://app.piloterr.com). `new PiloterrClient()` reads the `PILOTERR_API_KEY` environment variable.

## Quick start

```csharp
using Piloterr;

using var client = new PiloterrClient();
var response = await client.AmazonProductAsync(new AmazonProductParams { Query = "B09DFCB66S" });
Console.WriteLine(response.Json);
```

Parameter classes mirror the [API reference](https://app.piloterr.com/openapi). Use `response.Deserialize<MyType>()` to map the JSON onto your own types.

## Binary responses

Endpoints that return a file (image, PDF…) give you the bytes; `IsJson` tells both cases apart:

```csharp
var response = await client.WebsiteScreenshotAsync(new WebsiteScreenshotParams { Url = "https://example.com" });
if (!response.IsJson)
{
    await File.WriteAllBytesAsync("screenshot.png", response.Bytes);
}
```

## Async jobs

Any call accepts `is_async: true` (useful past the 60-second server limit): the response is then a `job_id`. `WaitForJobAsync` polls `GET /v1/jobs/{id}` until a terminal status (`CompletedJob`, `Error`, `NotFound`, `BadRequest`):

```csharp
var submitted = await client.AmazonProductAsync(new AmazonProductParams { Query = "B09DFCB66S", IsAsync = true });
var job = await client.WaitForJobAsync(
    submitted.Json.GetProperty("job_id").GetString()!,
    onProgress: j => Console.WriteLine($"{j.GetProperty("status")} {j.GetProperty("progress")}%"));
```

## GET or POST

Methods use GET when the endpoint supports it (query string). POST sends the same parameters as JSON:

```csharp
await client.AbcnetauArticleAsync(new AbcnetauArticleParams { Query = "https://www.abc.net.au/news/2026-12-06/nsw-we-are-one-hanukkah-event-honour-bondi-terror-attack-victims/107467442" }, new RequestOptions { Method = "POST" });
```

## Any endpoint

```csharp
var response = await client.RequestAsync("GET", "/v1/usage");
```

## Errors

```csharp
try
{
    await client.AmazonProductAsync(new AmazonProductParams { Query = "B09DFCB66S" });
}
catch (PiloterrApiException exception)
{
    Console.Error.WriteLine($"{exception.StatusCode}: {exception.Message}");
}
```

| Exception | When |
| --- | --- |
| `PiloterrConfigurationException` | Missing API key, invalid options or unsupported method. |
| `PiloterrSerializationException` | A required parameter is missing or a value can't be sent. |
| `PiloterrTransportException` | Network failure or timeout. |
| `PiloterrApiException` | Non-2xx status (`StatusCode`, `ErrorMessage`, `ResponseBody`, `RawResponse`). |
| `PiloterrResponseDecodingException` | A success response could not be decoded. |

All of them derive from `PiloterrException`. Caller cancellation surfaces as `OperationCanceledException`.

## Retries

Requests are retried up to 3 times after a network error, a `408`, `500`, `502`, `503` or `504`, or a rate limit — which the API returns as `401` (or `429`) with a `Rate limit exceeded` message. Per-key quota errors (`…: quota daily`) are not retried, nor are `400`, `402`, `404` or client-side timeouts. The delay starts at 1 second and grows 1.5× per retry (capped at 30 seconds); a `Retry-After` header wins.

```csharp
using var client = new PiloterrClient(new PiloterrClientOptions { MaxRetries = 5, RetryDelay = TimeSpan.FromMilliseconds(500) });
await client.AmazonProductAsync(new AmazonProductParams { Query = "B09DFCB66S" }, new RequestOptions { MaxRetries = 0 }); // one request without retries
```

## Batch requests

`BatchAsync` runs a function per item with at most 10 in flight (`concurrency`) and returns one `BatchResult` per item, in input order. A failing item never stops the others.

```csharp
string[] inputs = { "B09DFCB66S", "B0BSHF7WHW", "B08N5WRWNW" };
var results = await client.BatchAsync(inputs, (value, ct) =>
    client.AmazonProductAsync(new AmazonProductParams { Query = value }, cancellationToken: ct), concurrency: 5);
foreach (var result in results)
{
    if (result.Ok)
    {
        Console.WriteLine(result.Value!.Json);
    }
    else
    {
        Console.Error.WriteLine($"{inputs[result.Index]}: {result.Error!.Message}");
    }
}
```

| Constant | Default | Description |
| --- | --- | --- |
| `PiloterrClient.DefaultConcurrency` | `10` | Tasks run at the same time by batch |
| `PiloterrClient.DefaultTimeout` | `TimeSpan.FromSeconds(120)` | Request timeout |
| `PiloterrClient.MaxRetries` | `3` | Retry attempts after a network error, a 408/5xx or a rate limit |
| `PiloterrClient.RetryBackoffFactor` | `1.5` | Exponential backoff multiplier |
| `PiloterrClient.DefaultRetryDelay` | `TimeSpan.FromSeconds(1)` | Delay before the first retry |

## Configuration

```csharp
using var client = new PiloterrClient(new PiloterrClientOptions
{
    ApiKey = Environment.GetEnvironmentVariable("PILOTERR_API_KEY"),
    Timeout = TimeSpan.FromSeconds(60), // default 120 s
    HttpClient = myHttpClient,           // optional, you keep ownership
});
```

## Endpoints

897 methods, generated from the [OpenAPI document](https://app.piloterr.com/openapi).

| Method | HTTP | Description |
| --- | --- | --- |
| `AbcnetauArticleAsync` | GET / POST `/v2/abcnetau/article` | Read one ABC News Australia story: headline, byline, timestamps, and paragraphs. |
| `AbcnetauSearchAsync` | GET / POST `/v2/abcnetau/search` | List ABC News Australia stories from the front page, a section URL, or a keyword. |
| `AboutyouProductAsync` | GET / POST `/v2/aboutyou/product` | Read one About You product from a product URL or a keyword. A keyword opens the first search hit. Set region when the query does not alread… |
| `AboutyouSearchAsync` | GET / POST `/v2/aboutyou/search` | Search an About You shop with a keyword or a search URL. Pick the country with region, or let a full link choose the shop. Cards include br… |
| `ActionProductAsync` | GET / POST `/v2/action/product` | Action Product API: fetch full product page data from a product ID or URL on Action.com. Returns pricing, specs, images, breadcrumbs and av… |
| `ActionSearchAsync` | GET / POST `/v2/action/search` | Action Search API: search product listings by keyword or URL on Action.com across European locales. Returns prices, images, locale, currenc… |
| `ActuenvironnementArticleAsync` | GET / POST `/v2/actuenvironnement/article` | Read one Actu-Environnement story: headline, byline, timestamps, and paragraphs. |
| `ActuenvironnementSearchAsync` | GET / POST `/v2/actuenvironnement/search` | List Actu-Environnement stories from the front page or a keyword. |
| `AdidasProductAsync` | GET / POST `/v2/adidas/product` | Read an adidas.fr product, including the selling price and the sizes shown on the page. |
| `AdidasSearchAsync` | GET / POST `/v2/adidas/search` | Search adidas.fr by keyword and return product cards with the current selling price. |
| `AeromotorsProductAsync` | GET / POST `/v2/aeromotors/product` | One car part from aeromotors.fi. query is the full product URL. Prices stay in euros. |
| `AeromotorsSearchAsync` | GET / POST `/v2/aeromotors/search` | Car parts and accessories on aeromotors.fi. query is a parts keyword such as bosch, or a full search URL. page starts at 1. |
| `AidaSearchAsync` | GET / POST `/v2/aida/search` | Search AIDA cruises on aida.de. Returns dated departures with ship, ports, price in EUR, and pagination. |
| `AldiProductAsync` | GET / POST `/v2/aldi/product` | Aldi Product API: fetch full product page data from an Aldi URL or path slug. Returns pricing, images, description, category and cooling fl… |
| `AldiSearchAsync` | GET / POST `/v2/aldi/search` | Aldi Search API: list products from an Aldi category page URL or path across FR, DE, NL and Canarias shops. Returns prices, thumbnails and… |
| `AlibabaProductAsync` | GET / POST `/v2/alibaba/product` | Alibaba Product API. Fetch a full B2B product page by URL or product ID with optional locale subdomain. Browser rendering returns tiered pr… |
| `AlibabaSearchAsync` | GET / POST `/v2/alibaba/search` | Alibaba Search API. Query B2B product listings by keyword or search URL across 17 locale subdomains. Request mode returns prices, MOQ, sell… |
| `AliexpressProductAsync` | GET / POST `/v2/aliexpress/product` | AliExpress Product API: scrape live /item/ product pages from a full URL. Get title, images, seller identity, pricing, specs, delivery, and… |
| `AliexpressProductReviewsAsync` | GET / POST `/v2/aliexpress/product/reviews` | AliExpress Reviews API: list buyer reviews for a product id or item URL. Each review includes author, star rating, text, date, and photos w… |
| `AliexpressSearchAsync` | GET / POST `/v2/aliexpress/search` | AliExpress Search API: search by keyword or wholesale URL and get product listings with prices, ratings, sold counts, and pagination as JSO… |
| `AliexpressStoreProductAsync` | GET / POST `/v2/aliexpress/store/product` | AliExpress Store Product API: list products from an AliExpress seller store by URL or store ID. Returns store metadata and product cards (~… |
| `AljazeeraArticleAsync` | GET / POST `/v2/aljazeera/article` | Read one Al Jazeera story: headline, byline, timestamps, and paragraphs. |
| `AljazeeraSearchAsync` | GET / POST `/v2/aljazeera/search` | List Al Jazeera stories from the front page, a section URL, or a keyword. |
| `AllegroProductAsync` | GET / POST `/v2/allegro/product` | Allegro Product API. Extract full product page data from allegro.pl by URL (/produkt/, /oferta/, /ogloszenie/). Browser rendering, 300 cred… |
| `AllegroSearchAsync` | GET / POST `/v2/allegro/search` | Allegro Search API. Query product listings by keyword, optional page number, or full allegro.pl listing URL. Returns results with prices, s… |
| `AlmonitorArticleAsync` | GET / POST `/v2/almonitor/article` | Read one Al-Monitor story: headline, byline, timestamps, and paragraphs. |
| `AlmonitorSearchAsync` | GET / POST `/v2/almonitor/search` | List Al-Monitor stories from the front page or a keyword. |
| `AmazonProductAsync` | GET / POST `/v2/amazon/product` | Efficiently extract product details from Amazon for dynamic retail insights, including price, stock, features, and seller data. |
| `AmazonProductOfferAsync` | GET / POST `/v2/amazon/product/offer` | Efficiently extract details of third-party seller offers for any Amazon product across multiple marketplaces. |
| `AmazonSearchAsync` | GET / POST `/v2/amazon/search` | Efficiently scrape Amazon search results for real-time product data and insights across multiple Amazon marketplaces. |
| `ApartmentsPropertyAsync` | GET / POST `/v2/apartments/property` | Extract a full Apartments.com rental listing from a property URL, including amenities, gallery, description, geolocation, and unit details… |
| `ApartmentsSearchAsync` | GET / POST `/v2/apartments/search` | Search Apartments.com rentals from a full city or browse URL and retrieve prices, photos, addresses, phone numbers, and pagination via brow… |
| `ApoteaProductAsync` | GET / POST `/v2/apotea/product` | One product on apotea.se. query is the full product URL. Prices stay in SEK. Alvedon 500 mg 20 tablets is 34 kr, brand Alvedon, sku 5212, a… |
| `ApoteaSearchAsync` | GET / POST `/v2/apotea/search` | Search apotea.se. query is a keyword such as alvedon, or a full search URL. Prices stay in SEK. |
| `ArgenpropPropertyAsync` | GET / POST `/v2/argenprop/property` | Read one Argenprop listing from its URL or id. You get price, address, rooms, expenses, and the agent when the page shows them. |
| `ArgenpropSearchAsync` | GET / POST `/v2/argenprop/search` | Search Argenprop by neighbourhood or city. Set operation to venta or alquiler, and property_type such as departamentos or casas. Page with… |
| `ArgosProductAsync` | GET / POST `/v2/argos/product` | Read one Argos UK product. Pass the numeric product id in query, or the product URL. You get the price in pounds, brand, rating, and images. |
| `ArgosSearchAsync` | GET / POST `/v2/argos/search` | Search the Argos UK catalogue by keyword and page the results. Prices are in pounds. A one-word query that Argos turns into a brand page wi… |
| `ArstechnicaArticleAsync` | GET / POST `/v2/arstechnica/article` | Read one Ars Technica story: headline, byline, timestamps, and paragraphs. |
| `ArstechnicaSearchAsync` | GET / POST `/v2/arstechnica/search` | List Ars Technica stories from the front page, a section URL, or a keyword. |
| `ArxivPaperAsync` | GET / POST `/v2/arxiv/paper` | Fetch one arXiv paper by id or by an abs, pdf, or html URL. |
| `ArxivSearchAsync` | GET / POST `/v2/arxiv/search` | Search arXiv papers by keyword, author query such as au:einstein, or arXiv id. A paper URL returns 400. Page through results when the match… |
| `AsahiArticleAsync` | GET / POST `/v2/asahi/article` | Read one The Asahi Shimbun story: headline, byline, timestamps, and paragraphs. |
| `AsahiSearchAsync` | GET / POST `/v2/asahi/search` | List The Asahi Shimbun stories from the front page, a section URL, or a keyword. |
| `AsosProductAsync` | GET / POST `/v2/asos/product` | Read an ASOS product, including the selling price and sizes in stock. |
| `AsosSearchAsync` | GET / POST `/v2/asos/search` | Search ASOS by keyword and return product cards with the current selling price. |
| `AuchanProductAsync` | GET / POST `/v2/auchan/product` | Effortlessly extract product details from Auchan for dynamic business insights, including nutritional information, ingredients, ratings, an… |
| `AuchanSearchAsync` | GET / POST `/v2/auchan/search` | Extract Auchan product listings from keyword searches for insightful market analysis and competitive edge. |
| `AutoblogArticleAsync` | GET / POST `/v2/autoblog/article` | Read one Autoblog story: headline, byline, timestamps, and paragraphs. |
| `AutoblogSearchAsync` | GET / POST `/v2/autoblog/search` | List Autoblog stories from the front page or a keyword. |
| `AutodocProductAsync` | GET / POST `/v2/autodoc/product` | Scrape Autodoc product pages: price, specs, EAN, images, compatibility, and TecDoc-related vehicle data via the Related endpoint. |
| `AutodocProductRelatedAsync` | GET / POST `/v2/autodoc/product/related` | Vehicle fitment lines per maker for an Autodoc product. All parameters from Product fetch.params are required. |
| `AutodocSearchAsync` | GET / POST `/v2/autodoc/search` | Search Autodoc by URL: keyword pages use /search?keyword=… (e.g. frein on auto-doc.fr). Extract product cards, prices, and pagination. |
| `AutoeuropeResultAsync` | GET / POST `/v2/autoeurope/result` | Read one vehicle from an Auto Europe quote. Pass the offer id from Search, with the same pickup and dates. You get the supplier, the SIPP c… |
| `AutoeuropeSearchAsync` | GET / POST `/v2/autoeurope/search` | Quote a rental car on Auto Europe. Pass pickup, pickup date, and dropoff date. Region chooses the country site and its currency. The whole… |
| `Autoscout24AdAsync` | GET / POST `/v2/autoscout24/ad` | Read one AutoScout24 listing, including an inactive ad that still exposes the listing. Price, vehicle, seller, and location. (100 credits) |
| `Autoscout24SearchAsync` | GET / POST `/v2/autoscout24/search` | Search AutoScout24 listings from a search URL. Each card has make, model, numeric price, mileage, and the listing URL. (100 credits) |
| `AutotraderAdAsync` | GET / POST `/v2/autotrader/ad` | Extract full vehicle details from an AutoTrader UK car-details URL, including price, specs, gallery, seller, and description via browser re… |
| `AutotraderSearchAsync` | GET / POST `/v2/autotrader/search` | Search AutoTrader UK listings from a car-search URL and retrieve prices, specs, photos, seller info, and pagination via browser rendering. |
| `BbcArticleAsync` | GET / POST `/v2/bbc/article` | Read one BBC story: headline, byline, timestamps, topics, and paragraphs. |
| `BbcSearchAsync` | GET / POST `/v2/bbc/search` | List BBC News stories from the front page, a section URL, or a keyword search. |
| `BellingcatArticleAsync` | GET / POST `/v2/bellingcat/article` | Read one Bellingcat story: headline, byline, timestamps, and paragraphs. |
| `BellingcatSearchAsync` | GET / POST `/v2/bellingcat/search` | List Bellingcat stories from the front page, a section URL, or a keyword. |
| `BenzingaArticleAsync` | GET / POST `/v2/benzinga/article` | Read one Benzinga story: headline, byline, timestamps, and paragraphs. |
| `BenzingaSearchAsync` | GET / POST `/v2/benzinga/search` | List Benzinga stories from the front page or a keyword. |
| `BestbuyProductAsync` | GET / POST `/v2/bestbuy/product` | Get a Best Buy US or Canada product page: title, price, brand, stock, images, categories and specs via browser rendering. |
| `BestbuyProductReviewsAsync` | GET / POST `/v2/bestbuy/product/reviews` | Get customer reviews for a Best Buy product URL: rating, review text, author, photos and pagination. |
| `BestbuySearchAsync` | GET / POST `/v2/bestbuy/search` | Search Best Buy US or Canada by keyword or search URL. Returns product listings with price, rating and pagination via browser rendering. |
| `BetalistSearchAsync` | GET / POST `/v2/betalist/search` | Search BetaList startups by keyword or open a listing page. |
| `BetalistStartupAsync` | GET / POST `/v2/betalist/startup` | Get one BetaList startup, including its pitch, makers, and topics. |
| `BfmtvArticleAsync` | GET / POST `/v2/bfmtv/article` | Read one BFM Économie story: headline, byline, timestamps, and paragraphs. |
| `BfmtvSearchAsync` | GET / POST `/v2/bfmtv/search` | List BFM Économie stories from the front page or a keyword. |
| `BhphotovideoProductAsync` | GET / POST `/v2/bhphotovideo/product` | Read a B&H Photo Video product from its URL or id. Returns price, rating, specifications, and box contents. |
| `BhphotovideoSearchAsync` | GET / POST `/v2/bhphotovideo/search` | Search B&H Photo Video by keyword or search URL. Returns BH numbers, dollar prices, and a next page URL. |
| `BigmatProductAsync` | GET / POST `/v2/bigmat/product` | One BigMat product. query is the full product URL. The country is read from the host. |
| `BigmatSearchAsync` | GET / POST `/v2/bigmat/search` | Product search on the BigMat country sites. query is the keyword. region is fr, be, it, es, pt, or cz. page starts at 1. |
| `BildArticleAsync` | GET / POST `/v2/bild/article` | Read one Bild story: headline, byline, timestamps, and paragraphs. |
| `BildSearchAsync` | GET / POST `/v2/bild/search` | List Bild stories from the front page, a section URL, or a keyword. |
| `BillboardArticleAsync` | GET / POST `/v2/billboard/article` | Read one Billboard story: headline, byline, timestamps, and paragraphs. |
| `BillboardSearchAsync` | GET / POST `/v2/billboard/search` | List Billboard stories from the front page or a keyword. |
| `BingSearchAsync` | GET / POST `/v2/bing/search` | Scrape real-time Bing search results with full control over location, language, and pagination. |
| `BiopharmadiveArticleAsync` | GET / POST `/v2/biopharmadive/article` | Read one BioPharma Dive story: headline, byline, timestamps, and paragraphs. |
| `BiopharmadiveSearchAsync` | GET / POST `/v2/biopharmadive/search` | List BioPharma Dive stories from the front page or a keyword. |
| `BitibaProductAsync` | GET / POST `/v2/bitiba/product` | Read one product from a live Bitiba shop, including the selected variant price and the pack list. |
| `BitibaSearchAsync` | GET / POST `/v2/bitiba/search` | Search a live Bitiba country shop. Germany is the default. www.bitiba.com is closed and returns 400. |
| `BlandAdAsync` | GET / POST `/v2/bland/ad` | One Bland ad. query is the full /til-solu/ URL from search. Prices stay in ISK. |
| `BlandSearchAsync` | GET / POST `/v2/bland/search` | Classified ads on bland.is. query is a keyword such as iphone, or a full search URL. page starts at 1. Prices stay in ISK. |
| `BleacherreportArticleAsync` | GET / POST `/v2/bleacherreport/article` | Read one Bleacher Report story: headline, byline, timestamps, and paragraphs. |
| `BleacherreportSearchAsync` | GET / POST `/v2/bleacherreport/search` | List Bleacher Report stories from the front page or a keyword. |
| `BleepingcomputerArticleAsync` | GET / POST `/v2/bleepingcomputer/article` | Read one BleepingComputer story: headline, byline, timestamps, and paragraphs. |
| `BleepingcomputerSearchAsync` | GET / POST `/v2/bleepingcomputer/search` | List BleepingComputer stories from the front page or a keyword. |
| `BlocketAdAsync` | GET / POST `/v2/blocket/ad` | One Blocket classified. query is the full ad URL from a search result. |
| `BlocketSearchAsync` | GET / POST `/v2/blocket/search` | Blocket classifieds search. query is a keyword such as cykel, or a results URL. page starts at 1. Blocket Till salu, the general for-sale m… |
| `BolProductAsync` | GET / POST `/v2/bol/product` | Read one bol.com product by URL or product id, in nl, be-nl, or be-fr. You get the selling price, the list price, and the seller. |
| `BolSearchAsync` | GET / POST `/v2/bol/search` | Search bol.com by keyword. Region is nl, be-nl, or be-fr. Page the product cards. Sponsored ads can repeat across pages. |
| `BookingAttractionInfoAsync` | GET / POST `/v2/booking/attraction/info` | One Booking.com attraction page. |
| `BookingAttractionSearchAsync` | GET / POST `/v2/booking/attraction/search` | Things to do on Booking.com for a city or an attractions search URL. |
| `BookingCarSearchAsync` | GET / POST `/v2/booking/car/search` | Car rental city rates and suppliers from Booking.com cars pages. |
| `BookingDestinationCountriesAsync` | GET / POST `/v2/booking/destination/countries` | Booking.com country index with hotel counts. |
| `BookingDestinationInfoAsync` | GET / POST `/v2/booking/destination/info` | Booking hub for a country, region, city, district, landmark or airport URL. |
| `BookingFlightSearchAsync` | GET / POST `/v2/booking/flight/search` | Flight offers for an IATA pair such as PAR-LON, or a Booking flights URL. On an IATA pair, dates are optional. A flights URL is fetched as-… |
| `BookingHotelInfoAsync` | GET / POST `/v2/booking/hotel/info` | Property page: description, facilities, coordinates and photos for a Booking hotel URL. |
| `BookingHotelReviewsAsync` | GET / POST `/v2/booking/hotel/reviews` | Guest comments for a Booking hotel URL. Featured reviews on the property page are used when the review list is not rendered. |
| `BookingHotelSearchAsync` | GET / POST `/v2/booking/hotel/search` | Search Booking.com stays by city name, or by a city, region, district, landmark, airport or search URL. A hotel page URL belongs on hotel i… |
| `BookingLocationSearchAsync` | GET / POST `/v2/booking/location/search` | Autocomplete a place name, or a Booking city URL such as https://www.booking.com/city/fr/paris.fr.html. The URL is read as the place name.… |
| `BoulangerProductAsync` | GET / POST `/v2/boulanger/product` | Read one Boulanger product from its URL or product id. You get price, brand, rating, seller, and specifications. |
| `BoulangerSearchAsync` | GET / POST `/v2/boulanger/search` | Search Boulanger by keyword and page the product grid. Cards include price, brand, seller, and the product URL. |
| `BoursierArticleAsync` | GET / POST `/v2/boursier/article` | Read one Boursier.com story: headline, byline, timestamps, and paragraphs. |
| `BoursierSearchAsync` | GET / POST `/v2/boursier/search` | List Boursier.com stories from the front page or a keyword. |
| `BoursoramaArticleAsync` | GET / POST `/v2/boursorama/article` | Read one Boursorama story: headline, byline, timestamps, and paragraphs. |
| `BoursoramaSearchAsync` | GET / POST `/v2/boursorama/search` | List Boursorama stories from the front page or a keyword. |
| `BraveSearchAsync` | GET / POST `/v2/brave/search` | Access the Brave search engine results directly through our efficient Piloterr service for reliable data scraping. |
| `BreakingdefenseArticleAsync` | GET / POST `/v2/breakingdefense/article` | Read one Breaking Defense story: headline, byline, timestamps, and paragraphs. |
| `BreakingdefenseSearchAsync` | GET / POST `/v2/breakingdefense/search` | List Breaking Defense stories from the front page or a keyword. |
| `BricklinkProductAsync` | GET / POST `/v2/bricklink/product` | Read one BrickLink catalog item. |
| `BricklinkSearchAsync` | GET / POST `/v2/bricklink/search` | Search the BrickLink catalog. |
| `BrickwatchSearchAsync` | GET / POST `/v2/brickwatch/search` | Search Brickwatch France in English and return set cards with the current price. |
| `BrickwatchSetAsync` | GET / POST `/v2/brickwatch/set` | Read a Brickwatch set, including the current price, the Lego retail price, and retailer offers. |
| `BricodepotProductAsync` | GET / POST `/v2/bricodepot/product` | Read one Brico Dépôt product from its product URL. You get price, brand, SKU, and availability. |
| `BricodepotSearchAsync` | GET / POST `/v2/bricodepot/search` | Search Brico Dépôt with a /produits/ listing URL, not a keyword box. Page 2 is the same path with /2 at the end. |
| `BricoramaProductAsync` | GET / POST `/v2/bricorama/product` | Read one Bricorama product from its URL. You get price, brand, and the product details. |
| `BricoramaSearchAsync` | GET / POST `/v2/bricorama/search` | Search Bricorama by keyword or search URL and page the home-improvement grid. |
| `BusinessinsiderArticleAsync` | GET / POST `/v2/businessinsider/article` | Read one Business Insider story: headline, byline, timestamps, and paragraphs. |
| `BusinessinsiderSearchAsync` | GET / POST `/v2/businessinsider/search` | List Business Insider stories from the front page or a keyword. |
| `CanarymediaArticleAsync` | GET / POST `/v2/canarymedia/article` | Read one Canary Media story: headline, byline, timestamps, and paragraphs. |
| `CanarymediaSearchAsync` | GET / POST `/v2/canarymedia/search` | List Canary Media stories from the front page or a keyword. |
| `CapitalArticleAsync` | GET / POST `/v2/capital/article` | Read one Capital story: headline, byline, timestamps, and paragraphs. |
| `CapitalSearchAsync` | GET / POST `/v2/capital/search` | List Capital stories from the front page or a keyword. |
| `CapterraReviewsAsync` | GET / POST `/v2/capterra/reviews` | Reviews for one Capterra product. query is the product URL, for example https://www.capterra.com/p/211559/Trello/, or the numeric product i… |
| `CapterraSearchAsync` | GET / POST `/v2/capterra/search` | Products listed in one Capterra category. query is the category slug, for example project-management-software, or the category URL. page st… |
| `CarnivalSearchAsync` | GET / POST `/v2/carnival/search` | List Carnival cruise itineraries from the cruise search page: ship, ports, starting fare, and duration. |
| `CarrefourProductAsync` | GET / POST `/v2/carrefour/product` | Read one Carrefour.fr product from its page URL. Every product returns the same keys: price, brand, pack size, Nutriscore, categories, unit… |
| `CarrefourSearchAsync` | GET / POST `/v2/carrefour/search` | Search for products on Carrefour by keyword or URL, returning structured listings with prices, ratings, and pagination. |
| `CarrefourSuggestAsync` | GET / POST `/v2/carrefour/suggest` | Get product suggestions from Carrefour by keyword or EAN, returning matching products with pricing, availability, and product details. |
| `CastoramaProductAsync` | GET / POST `/v2/castorama/product` | Read one Castorama product from its URL. You get price, brand, and specifications. |
| `CastoramaSearchAsync` | GET / POST `/v2/castorama/search` | Search Castorama by keyword or search URL and page the DIY listings. Cards include title, price, and product link. |
| `CbsnewsArticleAsync` | GET / POST `/v2/cbsnews/article` | Read one CBS News story: headline, byline, timestamps, and paragraphs. |
| `CbsnewsSearchAsync` | GET / POST `/v2/cbsnews/search` | List CBS News stories from the front page, a section URL, or a keyword. |
| `CbssportsArticleAsync` | GET / POST `/v2/cbssports/article` | Read one CBS Sports story: headline, byline, timestamps, and paragraphs. |
| `CbssportsSearchAsync` | GET / POST `/v2/cbssports/search` | List CBS Sports stories from the front page or a keyword. |
| `CdiscountProductAsync` | GET / POST `/v2/cdiscount/product` | Extract full product details from a Cdiscount product page, including price, seller, ratings, specifications, and offers. |
| `CdiscountProductOfferAsync` | GET / POST `/v2/cdiscount/product/offer` | Retrieve all marketplace seller offers for a Cdiscount product, including prices, seller ratings, shipping costs, and availability. |
| `CdiscountSearchAsync` | GET / POST `/v2/cdiscount/search` | Extract product listings from Cdiscount search results or category pages for market intelligence and competitive analysis. |
| `CelebritycruisesSearchAsync` | GET / POST `/v2/celebritycruises/search` | Search Celebrity Cruises sailings from a listing URL or a search filter. locale selects the market. Each sailing includes the ship, nights,… |
| `CentrisPropertyAsync` | GET / POST `/v2/centris/property` | Read one Centris property from its URL or listing id. You get price, address, rooms, and the broker. |
| `CentrisSearchAsync` | GET / POST `/v2/centris/search` | Search Centris listings by city or by a full results URL. Use the English or French path. Page through properties for sale. |
| `CfnewsimmoArticleAsync` | GET / POST `/v2/cfnewsimmo/article` | Read one CFNEWS Immo story: headline, section, byline, and paragraphs. |
| `CfnewsimmoSearchAsync` | GET / POST `/v2/cfnewsimmo/search` | List CFNEWS Immo stories from the front page or a keyword. |
| `CfodiveArticleAsync` | GET / POST `/v2/cfodive/article` | Read one CFO Dive story: headline, byline, timestamps, and paragraphs. |
| `CfodiveSearchAsync` | GET / POST `/v2/cfodive/search` | List CFO Dive stories from the front page or a keyword. |
| `ChallengesArticleAsync` | GET / POST `/v2/challenges/article` | Read one Challenges story: headline, byline, timestamps, and paragraphs. |
| `ChallengesSearchAsync` | GET / POST `/v2/challenges/search` | List Challenges stories from the front page or a keyword. |
| `ChewyProductAsync` | GET / POST `/v2/chewy/product` | Read one Chewy product by URL or numeric id. The default mode is expert and returns the historical product cache. simple returns one snake_… |
| `ChewySearchAsync` | GET / POST `/v2/chewy/search` | Search Chewy by keyword or listing URL. The default mode is expert and returns the historical listing objects. simple returns short snake_c… |
| `Chrono24ProductAsync` | GET / POST `/v2/chrono24/product` | Read a Chrono24 listing. |
| `Chrono24SearchAsync` | GET / POST `/v2/chrono24/search` | Search Chrono24 listings by keyword and watch filters. |
| `ClarinArticleAsync` | GET / POST `/v2/clarin/article` | Read one Clarín story: headline, byline, timestamps, and paragraphs. |
| `ClarinSearchAsync` | GET / POST `/v2/clarin/search` | List Clarín stories from the front page, a section URL, or a keyword. |
| `ClearedjobsJobAsync` | GET / POST `/v2/clearedjobs/job` | Fetch one cleared job by its URL or by a slug that ends in the numeric id. |
| `ClearedjobsSearchAsync` | GET / POST `/v2/clearedjobs/search` | Search cleared jobs by keyword. Only the first HTML page is available, so pagination.next is null and page 2 returns 404. |
| `ClimatehomeArticleAsync` | GET / POST `/v2/climatehome/article` | Read one Climate Home News story: headline, byline, timestamps, and paragraphs. |
| `ClimatehomeSearchAsync` | GET / POST `/v2/climatehome/search` | List Climate Home News stories from the front page or a keyword. |
| `CnaArticleAsync` | GET / POST `/v2/cna/article` | Read one CNA story: headline, byline, timestamps, and paragraphs. |
| `CnaSearchAsync` | GET / POST `/v2/cna/search` | List CNA stories from the front page, a section URL, or a keyword. |
| `CnbcArticleAsync` | GET / POST `/v2/cnbc/article` | Read one CNBC story: headline, byline, timestamps, and paragraphs. |
| `CnbcSearchAsync` | GET / POST `/v2/cnbc/search` | List CNBC stories from the front page or a keyword. |
| `CnnArticleAsync` | GET / POST `/v2/cnn/article` | Read one CNN story: headline, byline, timestamps, and paragraphs. |
| `CnnSearchAsync` | GET / POST `/v2/cnn/search` | List CNN stories from the front page, a section URL, or a keyword. |
| `CointelegraphArticleAsync` | GET / POST `/v2/cointelegraph/article` | Read one Cointelegraph story. |
| `CointelegraphSearchAsync` | GET / POST `/v2/cointelegraph/search` | List Cointelegraph stories from the front page or a keyword. |
| `CompanyAsync` | GET / POST `/v2/company` | Retrieve comprehensive company data including financials, technologies, social profiles, and location by domain name. |
| `CoolblueProductAsync` | GET / POST `/v2/coolblue/product` | Read one Coolblue product by article id or product URL, in the region of that shop. |
| `CoolblueSearchAsync` | GET / POST `/v2/coolblue/search` | Search Coolblue with a product keyword. Region defaults to Belgium. Also use nl or de. Page through product cards. |
| `CoolshopProductAsync` | GET / POST `/v2/coolshop/product` | One product on www.coolshop.is, the Iceland shop. query is the full product URL. |
| `CoolshopSearchAsync` | GET / POST `/v2/coolshop/search` | Product search on www.coolshop.is, the Iceland shop. query is keywords such as lego, or a full search URL. page starts at 1. |
| `CopartLotAsync` | GET / POST `/v2/copart/lot` | Copart Lot API: retrieve structured auction lot data by lot number or URL. Specs, damage, bids, photos, yard location and sale status acros… |
| `CopartSearchAsync` | GET / POST `/v2/copart/search` | Copart Search API: search auction lots by keyword or URL across Copart regional sites. Returns lot listings and pagination. |
| `CorriereArticleAsync` | GET / POST `/v2/corriere/article` | Read one Corriere della Sera story: headline, byline, timestamps, and paragraphs. |
| `CorriereSearchAsync` | GET / POST `/v2/corriere/search` | List Corriere della Sera stories from the front page, a section URL, or a keyword. |
| `CostacrociereSearchAsync` | GET / POST `/v2/costacrociere/search` | Search Costa Crociere sailings for one market. A port keyword prefers the embark port. Each sailing includes the ship, dates, ports, and th… |
| `CostcoProductAsync` | GET / POST `/v2/costco/product` | Costco Product API: fetch full product page data from a product ID or URL across regional Costco sites. Returns pricing, availability, rati… |
| `CostcoSearchAsync` | GET / POST `/v2/costco/search` | Costco Search API: search product listings by keyword or URL across 13 regional Costco sites. Returns prices, availability, review counts a… |
| `CourthousenewsArticleAsync` | GET / POST `/v2/courthousenews/article` | Read one Courthouse News story: headline, byline, timestamps, and paragraphs. |
| `CourthousenewsSearchAsync` | GET / POST `/v2/courthousenews/search` | List Courthouse News stories from the front page or a keyword. |
| `CraigslistAdAsync` | GET / POST `/v2/craigslist/ad` | Read one Craigslist ad, including its price, location, posted time, description, and images. |
| `CraigslistSearchAsync` | GET / POST `/v2/craigslist/search` | List Craigslist ads on a city board. A keyword opens the New York for-sale board. A full Craigslist URL is used as given. |
| `CrunchbaseCompanyInfoAsync` | GET / POST `/v2/crunchbase/company/info` | Convert URLs into detailed Crunchbase profiles for immediate company insights. |
| `CrunchbaseEventAsync` | GET / POST `/v2/crunchbase/event` | Retrieve detailed Crunchbase event profiles with speakers, sponsors, exhibitors, and press timelines. |
| `CrunchbaseFundingRoundAsync` | GET / POST `/v2/crunchbase/funding_round` | Retrieve full details of a specific Crunchbase funding round including investors and press timeline. |
| `CrunchbaseFundingRoundsAsync` | GET / POST `/v2/crunchbase/funding_rounds` | Monitor funding history and financial milestones of companies with Crunchbase data. |
| `CrunchbasePeopleInfoAsync` | GET / POST `/v2/crunchbase/people/info` | Retrieve detailed Crunchbase profiles for individuals including career history, investments, and board positions. |
| `CrunchbaseSearchAsync` | GET / POST `/v2/crunchbase/search` | Search Crunchbase for companies and people by keyword and retrieve their profiles and Crunchbase identifiers. |
| `CulturaProductAsync` | GET / POST `/v2/cultura/product` | Read one Cultura product from its URL or SKU. You get price, EAN, seller, condition, and stock wording. |
| `CulturaSearchAsync` | GET / POST `/v2/cultura/search` | Search Cultura by keyword and page through books, games, and culture products. Cards include title, price, availability, and the product li… |
| `CyberscoopArticleAsync` | GET / POST `/v2/cyberscoop/article` | Read one CyberScoop story: headline, byline, timestamps, and paragraphs. |
| `CyberscoopSearchAsync` | GET / POST `/v2/cyberscoop/search` | List CyberScoop stories from the front page or a keyword. |
| `CybersecuritydiveArticleAsync` | GET / POST `/v2/cybersecuritydive/article` | Read one Cybersecurity Dive story: headline, byline, timestamps, and paragraphs. |
| `CybersecuritydiveSearchAsync` | GET / POST `/v2/cybersecuritydive/search` | List Cybersecurity Dive stories from the front page or a keyword. |
| `DaftPropertyAsync` | GET / POST `/v2/daft/property` | One daft.ie property. query is the full property URL, the url field from a search result. The object adds description, images, seller_phone… |
| `DaftSearchAsync` | GET / POST `/v2/daft/search` | Property listings on daft.ie. query is a location slug such as ireland or dublin, or a full results URL. section is sale, rent, share, new,… |
| `DailydevPostAsync` | GET / POST `/v2/dailydev/post` | Fetch one public daily.dev post by URL, slug, or id. |
| `DailydevSearchAsync` | GET / POST `/v2/dailydev/search` | Search public daily.dev posts by keyword or by a tag, source, or squad URL. |
| `DailymaverickArticleAsync` | GET / POST `/v2/dailymaverick/article` | Read one Daily Maverick story: headline, byline, timestamps, and paragraphs. |
| `DailymaverickSearchAsync` | GET / POST `/v2/dailymaverick/search` | List Daily Maverick stories from the front page, a section URL, or a keyword. |
| `DarkreadingArticleAsync` | GET / POST `/v2/darkreading/article` | Read one Dark Reading story: headline, byline, timestamps, and paragraphs. |
| `DarkreadingSearchAsync` | GET / POST `/v2/darkreading/search` | List Dark Reading stories from the front page or a keyword. |
| `DartyProductAsync` | GET / POST `/v2/darty/product` | Read one Darty product sheet from a product URL or a Darty product id. You get price, brand, availability, rating, and specifications. |
| `DartySearchAsync` | GET / POST `/v2/darty/search` | Search Darty by keyword or search URL and page through the listing. Each card has title, price, brand, seller, and product link. |
| `DatasetsLinkedinCompanyAsync` | POST `/v2/datasets/linkedin/company` | Query the LinkedIn company dataset with Elasticsearch Query DSL. Filter by name, domain, industry, headcount, and country. POST-only, 100 c… |
| `DbaAdAsync` | GET / POST `/v2/dba/ad` | One DBA classified. query is the full ad URL from a search result. |
| `DbaSearchAsync` | GET / POST `/v2/dba/search` | DBA classifieds search. query is a keyword such as cykel, or a results URL. page starts at 1. DBA Markedspladsen, the general classifieds m… |
| `DeadlineArticleAsync` | GET / POST `/v2/deadline/article` | Read one Deadline story: headline, byline, timestamps, and paragraphs. |
| `DeadlineSearchAsync` | GET / POST `/v2/deadline/search` | List Deadline stories from the front page or a keyword. |
| `DealseekDealAsync` | GET / POST `/v2/dealseek/deal` | Fetch one DealSeek deal as a flat object, with the current price and the date the offer stays valid when the page publishes it. |
| `DealseekSearchAsync` | GET / POST `/v2/dealseek/search` | List current DealSeek deals for a keyword or a listing URL, with the price printed on each card. |
| `DecathlonProductAsync` | GET / POST `/v2/decathlon/product` | Read one Decathlon product from a product URL, a product path, or a keyword. A keyword uses the first search hit. Set region when the query… |
| `DecathlonSearchAsync` | GET / POST `/v2/decathlon/search` | Search a Decathlon shop with a keyword or a search URL. Choose the country with region, or let a full link pick the shop, then page through… |
| `DecryptArticleAsync` | GET / POST `/v2/decrypt/article` | Read one Decrypt story: headline, byline, timestamps, and paragraphs. |
| `DecryptSearchAsync` | GET / POST `/v2/decrypt/search` | List Decrypt stories from the front page or a keyword. |
| `DefensenewsArticleAsync` | GET / POST `/v2/defensenews/article` | Read one Defense News story: headline, byline, timestamps, and paragraphs. |
| `DefensenewsSearchAsync` | GET / POST `/v2/defensenews/search` | List Defense News stories from the front page or a keyword. |
| `DemocracynowArticleAsync` | GET / POST `/v2/democracynow/article` | Read one Democracy Now story: headline, byline, timestamps, and paragraphs. |
| `DemocracynowSearchAsync` | GET / POST `/v2/democracynow/search` | List Democracy Now stories from the front page or a keyword. |
| `DepopProductAsync` | GET / POST `/v2/depop/product` | Read a Depop listing: price, condition, and seller. |
| `DepopSearchAsync` | GET / POST `/v2/depop/search` | Search Depop listings. country selects the page location and the card currency. |
| `DespegarAdAsync` | GET / POST `/v2/despegar/ad` | One Despegar hotel from its detail URL. review_score and review_count come from the hotel record. |
| `DespegarFlightSearchAsync` | GET / POST `/v2/despegar/flight/search` | Route fares from Despegar. query is BUE-MAD, Buenos Aires - Madrid, or a flights URL such as https://www.despegar.com.ar/vuelos/bue/mad/. D… |
| `DespegarHotelRoomsAsync` | GET / POST `/v2/despegar/hotel/rooms` | Room offers for one Despegar hotel and one stay. query is the accommodations detail URL, or the numeric hotel id together with check_in, ch… |
| `DespegarLocationSearchAsync` | GET / POST `/v2/despegar/location/search` | Resolve a city, airport or hotel name, or a Despegar results URL, to a destination id. A results URL is reduced to the place id in the path… |
| `DespegarSearchAsync` | GET / POST `/v2/despegar/search` | Search Despegar hotels by city name or by an accommodations URL. Dates are optional. If both are omitted, the stay is 3 nights starting 21… |
| `DevhuntProductAsync` | GET / POST `/v2/devhunt/product` | Fetch one DevHunt tool from its URL or slug. |
| `DevhuntSearchAsync` | GET / POST `/v2/devhunt/search` | List DevHunt tools from the homepage, a category URL, or a keyword. |
| `DigikeyProductAsync` | GET / POST `/v2/digikey/product` | Get a DigiKey product page: part numbers, manufacturer, price tiers, stock, images, datasheet and specs via browser rendering. |
| `DigikeySearchAsync` | GET / POST `/v2/digikey/search` | Search DigiKey country sites by keyword or result/filter URL. Returns category branches or product listings with pagination via browser ren… |
| `DiorProductAsync` | GET / POST `/v2/dior/product` | Read a Dior product page. |
| `DoajArticleAsync` | GET / POST `/v2/doaj/article` | Fetch one DOAJ article by its id or by a doaj.org article URL. |
| `DoajJournalAsync` | GET / POST `/v2/doaj/journal` | Fetch one DOAJ journal by ISSN, journal id, or a doaj.org toc URL. |
| `DoajSearchAsync` | GET / POST `/v2/doaj/search` | Search DOAJ articles or journals. kind is article (default) or journal. Article ids and journal ISSNs are the detail keys. |
| `DomainDnsblAsync` | GET / POST `/v2/domain/dnsbl` | Check if a domain or IP address is listed in DNS-based blacklists (DNSBL), with detailed provider-level detection and category information. |
| `DomainMaliciousAsync` | GET / POST `/v2/domain/malicious` | Check if a domain or IP address has been flagged as malicious across multiple threat intelligence feeds, with source attribution. |
| `DomainWhoisAsync` | GET / POST `/v2/domain/whois` | Retrieve WHOIS registration data for any domain, including registration dates, registrar details, name servers, and contact information. |
| `DomaincomauPropertyAsync` | GET / POST `/v2/domaincomau/property` | Read one Domain.com.au listing from its URL. The response is a flat object with price, address, agency, and photos. |
| `DomaincomauSearchAsync` | GET / POST `/v2/domaincomau/search` | Search Domain.com.au by suburb. mode is sale, rent, or sold. page starts at 1. Each card has a dollar price and a price label rebuilt from… |
| `DonedealAdAsync` | GET / POST `/v2/donedeal/ad` | Read one DoneDeal ad, including its price, location, date, description, images, and seller. |
| `DonedealSearchAsync` | GET / POST `/v2/donedeal/search` | List DoneDeal classifieds for a keyword or a search URL, with price, location, and the date the page publishes. |
| `DuckduckgoSearchAsync` | GET / POST `/v2/duckduckgo/search` | Query DuckDuckGo via API and retrieve structured organic results with region and language. |
| `E360ArticleAsync` | GET / POST `/v2/e360/article` | Read one Yale Environment 360 story: headline, byline, timestamps, and paragraphs. |
| `E360SearchAsync` | GET / POST `/v2/e360/search` | List Yale Environment 360 stories from the front page or a keyword. |
| `EbayProductAsync` | GET / POST `/v2/ebay/product` | eBay Product API: one listing on a supported eBay site, by URL or item id (300 credits). |
| `EbaySearchAsync` | GET / POST `/v2/ebay/search` | eBay Search API: search listings on supported eBay sites. Returns price, seller, and pagination (300 credits). |
| `ElcorteinglesProductAsync` | GET / POST `/v2/elcorteingles/product` | El Corte Inglés Product API. Fetch a full product page from elcorteingles.es by URL or product id. Returns pricing, stock, images and ident… |
| `ElcorteinglesSearchAsync` | GET / POST `/v2/elcorteingles/search` | El Corte Inglés Search API. Search product listings on elcorteingles.es by keyword or URL. Returns prices, brands, images and pagination vi… |
| `EleclercProductAsync` | GET / POST `/v2/eleclerc/product` | Read one E.Leclerc product by EAN or product URL. Pass store_id for that store's drive and click-and-collect price. A store with no row for… |
| `EleclercSearchAsync` | GET / POST `/v2/eleclerc/search` | Search E.Leclerc products by keyword, with pagination. store_id biases the list, and national offers stay mixed in. Compare one EAN across… |
| `EleclercSuggestAsync` | GET / POST `/v2/eleclerc/suggest` | Get instant product autocomplete suggestions from E.Leclerc for a given keyword or EAN. |
| `ElectrekArticleAsync` | GET / POST `/v2/electrek/article` | Read one Electrek story: headline, byline, timestamps, and paragraphs. |
| `ElectrekSearchAsync` | GET / POST `/v2/electrek/search` | List Electrek stories from the front page, a section URL, or a keyword. |
| `ElkjopProductAsync` | GET / POST `/v2/elkjop/product` | Product detail from Elgiganten Denmark, Elgiganten Sweden, or Elkjøp Norway. query is the full product URL. The price stays in DKK, SEK, or… |
| `ElkjopSearchAsync` | GET / POST `/v2/elkjop/search` | Search Elgiganten Denmark, Elgiganten Sweden, or Elkjøp Norway. query is a product keyword such as hovedtelefoner, or a full search URL. re… |
| `ElkoProductAsync` | GET / POST `/v2/elko/product` | One product on elko.is. query is the full product URL. |
| `ElkoSearchAsync` | GET / POST `/v2/elko/search` | Product search on elko.is. query is keywords such as iphone, or a full search URL. page starts at 1. |
| `ElmundoArticleAsync` | GET / POST `/v2/elmundo/article` | Read one El Mundo story: headline, byline, timestamps, and paragraphs. |
| `ElmundoSearchAsync` | GET / POST `/v2/elmundo/search` | List El Mundo stories from the front page, a section URL, or a keyword. |
| `ElpaisArticleAsync` | GET / POST `/v2/elpais/article` | Read one El País story: headline, byline, timestamps, and paragraphs. |
| `ElpaisSearchAsync` | GET / POST `/v2/elpais/search` | List El País stories from the front page, a section URL, or a keyword. |
| `EmailAnalyzesAsync` | GET / POST `/v2/email/analyzes` | Analyze a domain to retrieve its email infrastructure. Microsoft 365 and Google Workspace domains, SPF records, and DNS configurations. |
| `EmailFinderAsync` | GET / POST `/v2/email/finder` | Find verified professional email addresses by combining a person's full name with their company domain or company name. |
| `EmailVerifyAsync` | GET / POST `/v2/email/verify` | Verify whether an email address is valid and deliverable, returning a clear status to prevent bounces and maintain list hygiene. |
| `EndclothingProductAsync` | GET / POST `/v2/endclothing/product` | Read an END. Clothing product, including the selling price shown on the page. |
| `EndclothingSearchAsync` | GET / POST `/v2/endclothing/search` | Search END. Clothing and return product cards with the shelf price. |
| `EndpointsArticleAsync` | GET / POST `/v2/endpoints/article` | Read one Endpoints News story: headline, byline, timestamps, and paragraphs. |
| `EndpointsSearchAsync` | GET / POST `/v2/endpoints/search` | List Endpoints News stories from the front page or a keyword. |
| `EpicgamesProductAsync` | GET / POST `/v2/epicgames/product` | Get an Epic Games Store game from its URL or slug, including the price shown on the page. |
| `EpicgamesSearchAsync` | GET / POST `/v2/epicgames/search` | Search the Epic Games Store by keyword and return game cards with the price shown on the page. |
| `EtsyListingAsync` | GET / POST `/v2/etsy/listing` | Retrieve one Etsy listing by URL or listing id. |
| `EtsySearchAsync` | GET / POST `/v2/etsy/search` | Search Etsy listings by keyword, search URL, or shop URL. |
| `EurogamerArticleAsync` | GET / POST `/v2/eurogamer/article` | Read one Eurogamer story: headline, byline, timestamps, and paragraphs. |
| `EurogamerSearchAsync` | GET / POST `/v2/eurogamer/search` | List Eurogamer stories from the front page or a keyword. |
| `EuronewsArticleAsync` | GET / POST `/v2/euronews/article` | Read one Euronews story: headline, byline, timestamps, and paragraphs. |
| `EuronewsSearchAsync` | GET / POST `/v2/euronews/search` | List Euronews stories from the front page, a section URL, or a keyword. |
| `EuropagesCompanyAsync` | GET / POST `/v2/europages/company` | Europages company profile with address, supplier type and the products listed on the page (100 credits). |
| `EuropagesSearchAsync` | GET / POST `/v2/europages/search` | Search Europages suppliers by keyword or category URL. Returns company cards and pagination (100 credits). |
| `EventbriteEventAsync` | GET / POST `/v2/eventbrite/event` | Get one Eventbrite event by detail URL or numeric id: venue, organizer, schedule, and description (100 credits). |
| `EventbriteSearchAsync` | GET / POST `/v2/eventbrite/search` | Search Eventbrite events by keyword or paste a city/category URL. Returns event cards and pagination (100 credits). |
| `ExpediaAdAsync` | GET / POST `/v2/expedia/ad` | Fetch one Expedia hotel from its information URL: name, postal address, and amenity groups. |
| `ExpediaFlightAsync` | GET / POST `/v2/expedia/flight` | Search Expedia flights by airport route and dates, or by a flight search URL. Each offer includes the airline, times, stops, and displayed… |
| `ExpediaSearchAsync` | GET / POST `/v2/expedia/search` | Execute a hotel search on Expedia using a direct search URL and receive structured hotel listings with prices, ratings, and availability. |
| `FashionphileProductAsync` | GET / POST `/v2/fashionphile/product` | Load one Fashionphile product from a handle or a product URL. Keywords and search URLs belong on the search endpoint. |
| `FashionphileSearchAsync` | GET / POST `/v2/fashionphile/search` | Search Fashionphile by keywords, a search URL, a collection URL, or a products.json URL. A product handle or product URL belongs on the pro… |
| `FastcompanyArticleAsync` | GET / POST `/v2/fastcompany/article` | Read one Fast Company story: headline, byline, timestamps, and paragraphs. |
| `FastcompanySearchAsync` | GET / POST `/v2/fastcompany/search` | List Fast Company stories from the front page or a keyword. |
| `FazArticleAsync` | GET / POST `/v2/faz/article` | Read one Frankfurter Allgemeine story: headline, byline, timestamps, and paragraphs. |
| `FazSearchAsync` | GET / POST `/v2/faz/search` | List Frankfurter Allgemeine stories from the front page, a section URL, or a keyword. |
| `FazierProductAsync` | GET / POST `/v2/fazier/product` | Get one Fazier launch, including its pitch, makers, and product URL. |
| `FazierSearchAsync` | GET / POST `/v2/fazier/search` | List Fazier product launches for a day, a week, or a keyword. |
| `FeedbackAsync` | POST `/v2/feedback` | Tell the Piloterr team about a problem or a need you met with this API: an error, wrong or missing data, docs that do not match the API, fr… |
| `FiercepharmaArticleAsync` | GET / POST `/v2/fiercepharma/article` | Read one Fierce Pharma story: headline, byline, timestamps, and paragraphs. |
| `FiercepharmaSearchAsync` | GET / POST `/v2/fiercepharma/search` | List Fierce Pharma stories from the front page or a keyword. |
| `FinderChewyProductsAsync` | GET `/v2/finder/chewy-products` | Find Chewy product URLs by product name, ID, or any combination of filters to use in product detail and rendering API calls. |
| `FinderEleclercStoresAsync` | GET `/v2/finder/eleclerc-stores` | Search Eleclerc stores by name or city to retrieve contact details, opening hours, and geolocation. |
| `FinderGoogleCountriesAsync` | GET `/v2/finder/google-countries` | Search the list of Google-supported countries by name or country code to use in Google Search API requests. |
| `FinderGoogleLanguagesAsync` | GET `/v2/finder/google-languages` | Search the list of Google-supported languages by name to retrieve language codes for use in Google Search API requests. |
| `FinderGoogleLocationsAsync` | GET `/v2/finder/google-locations` | Search Google-supported locations by name to retrieve location IDs and GPS coordinates for geo-targeted search API calls. |
| `FinderLeroymerlinProductsAsync` | GET `/v2/finder/leroymerlin-products` | Find Leroy Merlin product URLs by product name, ID, or any combination of filters to use in product detail and rendering API calls. |
| `FinderLeroymerlinStoresAsync` | GET `/v2/finder/leroymerlin-stores` | Search Leroy Merlin stores by name, city or postal code to retrieve their store ID, slug, address and store locator URL. |
| `FinderLinkedinIndustriesAsync` | GET `/v2/finder/linkedin-industries` | Search LinkedIn industry taxonomy to retrieve industry IDs and hierarchies for use in LinkedIn API calls and data enrichment. |
| `FinderMrbricolageStoresAsync` | GET `/v2/finder/mrbricolage-stores` | Search Mr.Bricolage stores by name, city or postal code to retrieve their store ID, slug, contact information and geolocation. |
| `FinnAdAsync` | GET / POST `/v2/finn/ad` | One FINN Torget classified. query is the full ad URL from a search result. |
| `FinnSearchAsync` | GET / POST `/v2/finn/search` | FINN Torget classifieds search. query is a keyword such as sykkel, or a results URL. page starts at 1. FINN Torget only, the marketplace of… |
| `FiverrProfileInfoAsync` | GET / POST `/v2/fiverr/profile/info` | Extract complete public profile data from any Fiverr seller, including gigs, ratings, reviews, skills, portfolio, and consultation pricing. |
| `FiverrSearchAsync` | GET / POST `/v2/fiverr/search` | Search Fiverr gigs using a direct search URL and receive paginated listings with seller information, gig titles, images, and seller levels. |
| `FlipkartProductAsync` | GET / POST `/v2/flipkart/product` | Read one Flipkart product page, including price, highlights, and reviews. |
| `FlipkartSearchAsync` | GET / POST `/v2/flipkart/search` | List Flipkart products from a keyword or a search URL. |
| `FnacProductAsync` | GET / POST `/v2/fnac/product` | Read one Fnac product from its URL or product id. You get the price, brand, EAN, seller, and rating. |
| `FnacSearchAsync` | GET / POST `/v2/fnac/search` | Search Fnac for a keyword or a SearchResult URL. Each card has the product id, name, price, seller, and stock. |
| `FolhaArticleAsync` | GET / POST `/v2/folha/article` | Read one Folha de S.Paulo story: headline, byline, timestamps, and paragraphs. |
| `FolhaSearchAsync` | GET / POST `/v2/folha/search` | List Folha de S.Paulo stories from the front page, a section URL, or a keyword. |
| `ForbesArticleAsync` | GET / POST `/v2/forbes/article` | Read one Forbes story: headline, byline, timestamps, and paragraphs. |
| `ForbesSearchAsync` | GET / POST `/v2/forbes/search` | List Forbes stories from the front page or a keyword. |
| `ForeignpolicyArticleAsync` | GET / POST `/v2/foreignpolicy/article` | Read one Foreign Policy story: headline, byline, timestamps, and paragraphs. |
| `ForeignpolicySearchAsync` | GET / POST `/v2/foreignpolicy/search` | List Foreign Policy stories from the front page or a keyword. |
| `Forever21ProductAsync` | GET / POST `/v2/forever21/product` | Read a Forever 21 product by handle or URL. |
| `FortuneArticleAsync` | GET / POST `/v2/fortune/article` | Read one Fortune story: headline, byline, timestamps, and paragraphs. |
| `FortuneSearchAsync` | GET / POST `/v2/fortune/search` | List Fortune stories from the front page or a keyword. |
| `FotocasaAdAsync` | GET / POST `/v2/fotocasa/ad` | Get a full Fotocasa listing by URL: price, features, coordinates, energy certificate, images, and agency (browser rendering, 200 credits). |
| `FotocasaSearchAsync` | GET / POST `/v2/fotocasa/search` | Search Fotocasa listings by city or search URL. Returns prices, rooms, area, coordinates, and agency data via browser rendering (200 credit… |
| `FoxnewsArticleAsync` | GET / POST `/v2/foxnews/article` | Read one Fox News story: headline, byline, timestamps, and paragraphs. |
| `FoxnewsSearchAsync` | GET / POST `/v2/foxnews/search` | List Fox News stories from the front page, a section URL, or a keyword. |
| `France24ArticleAsync` | GET / POST `/v2/france24/article` | Read one France 24 story: headline, byline, timestamps, and paragraphs. |
| `France24SearchAsync` | GET / POST `/v2/france24/search` | List France 24 stories from the front page, a section URL, or a keyword. |
| `FranceinfoArticleAsync` | GET / POST `/v2/franceinfo/article` | Read one France Info story: headline, byline, timestamps, and paragraphs. |
| `FranceinfoSearchAsync` | GET / POST `/v2/franceinfo/search` | List France Info stories from the front page, a section URL, or a keyword. |
| `FranchisedirectFranchiseAsync` | GET / POST `/v2/franchisedirect/franchise` | Read one Franchise Direct profile: cash requirement, franchise fee, investment range, and training. |
| `FranchisedirectSearchAsync` | GET / POST `/v2/franchisedirect/search` | Search Franchise Direct listings by keyword or listing URL. Each card includes a USD cash figure and a numeric minimum. |
| `FreightwavesArticleAsync` | GET / POST `/v2/freightwaves/article` | Read one FreightWaves story: headline, byline, timestamps, and paragraphs. |
| `FreightwavesSearchAsync` | GET / POST `/v2/freightwaves/search` | List FreightWaves stories from the front page or a keyword. |
| `FressnapfProductAsync` | GET / POST `/v2/fressnapf/product` | Read a Fressnapf Germany product sheet from its URL. Returns sku, GTIN, euro price, unit price, and pack variants. |
| `FressnapfSearchAsync` | GET / POST `/v2/fressnapf/search` | Search Fressnapf Germany by keyword or category URL. Returns product cards with euro prices and pagination. |
| `FromjapanAuctionAsync` | GET / POST `/v2/fromjapan/auction` | Retrieve one From Japan Yahoo auction, including the yen price, photos, and the translated title for the selected language. |
| `FromjapanSearchAsync` | GET / POST `/v2/fromjapan/search` | Search From Japan across Yahoo auctions and Japanese shops, and return titles, yen prices, and the language of the storefront. |
| `FundaPropertyAsync` | GET / POST `/v2/funda/property` | Read one Funda listing from its URL. You get the asking price, living area, and the feature groups. |
| `FundaSearchAsync` | GET / POST `/v2/funda/search` | Search Funda by place. Set offering to koop for sale or huur for rent, then page the listings. |
| `G2ProductInfoAsync` | GET / POST `/v2/g2/product/info` | Read a G2 product reviews page: rating, pricing, categories, alternatives, screenshots, and the reviews shown on the page. |
| `GamekultArticleAsync` | GET / POST `/v2/gamekult/article` | Read one Gamekult story: headline, byline, timestamps, and paragraphs. |
| `GamekultSearchAsync` | GET / POST `/v2/gamekult/search` | List Gamekult stories from the front page or a keyword. |
| `GithubUserInfoAsync` | GET / POST `/v2/github/user/info` | Retrieve public GitHub user profile data including bio, company, location, follower count, repositories, and associated email addresses. |
| `GlassdoorCompanyInfoAsync` | GET / POST `/v2/glassdoor/company/info` | Get one Glassdoor company profile by URL or employer id (200 credits). |
| `GlassdoorCompanySearchAsync` | GET / POST `/v2/glassdoor/company/search` | Search Glassdoor employers by keyword across country sites (200 credits). |
| `GlassdoorJobInfoAsync` | GET / POST `/v2/glassdoor/job/info` | Get one Glassdoor job listing by URL or jl id. |
| `GlassdoorJobSearchAsync` | GET / POST `/v2/glassdoor/job/search` | Search Glassdoor jobs by keyword or SEO URL, with domain and filters (200 credits). |
| `GlobeandmailArticleAsync` | GET / POST `/v2/globeandmail/article` | Read one The Globe and Mail story: headline, byline, timestamps, and paragraphs. |
| `GlobeandmailSearchAsync` | GET / POST `/v2/globeandmail/search` | List The Globe and Mail stories from the front page, a section URL, or a keyword. |
| `GlobestArticleAsync` | GET / POST `/v2/globest/article` | Read one GlobeSt story: headline, byline, timestamps, and paragraphs. |
| `GlobestSearchAsync` | GET / POST `/v2/globest/search` | List GlobeSt stories from the front page or a keyword. |
| `GoatPricesAsync` | GET / POST `/v2/goat/prices` | Read GOAT size prices for US, France, or the UK. |
| `GoatProductAsync` | GET / POST `/v2/goat/product` | Read a GOAT product. |
| `GoatSearchAsync` | GET / POST `/v2/goat/search` | Search GOAT products. |
| `GoatTrendsAsync` | GET / POST `/v2/goat/trends` | List trending GOAT products. |
| `GoodreadsBookAsync` | GET / POST `/v2/goodreads/book` | Read one Goodreads book by the numeric id from search, such as 44767458 for Dune. |
| `GoodreadsSearchAsync` | GET / POST `/v2/goodreads/search` | Search Goodreads books by keyword. pagination.next is a Goodreads search URL for the following page. |
| `GoogleImagesAsync` | GET / POST `/v2/google/images` | Google Images Scraper API – bringing the power of visual search to your fingertips. |
| `GoogleJobsAsync` | GET / POST `/v2/google/jobs` | Extract job listings from Google Careers for enhanced recruitment and market analysis. |
| `GoogleMapsAsync` | GET / POST `/v2/google/maps` | Extract comprehensive company data from Google Maps for enhanced business insights. |
| `GoogleNewsAsync` | GET / POST `/v2/google/news` | Extract real-time news articles from Google News with advanced filtering by topic, location, language, and pagination. |
| `GoogleSearchAsync` | GET / POST `/v2/google/search` | Scrape real-time Google search results with organic listings, knowledge graph, related searches, and advanced filters. |
| `GoogleSearchAiAsync` | GET / POST `/v2/google/search/ai` | Scrape real-time Google AI Mode answers: text_blocks, references, and shopping_results. |
| `GoogleSearchAutocompleteAsync` | GET / POST `/v2/google/search/autocomplete` | Retrieve real-time Google Search autocomplete suggestions for any query, with support for language and country localization. |
| `GoogleShoppingAsync` | GET / POST `/v2/google/shopping` | Search Google Shopping and retrieve structured product listings with prices, ratings, merchants, and product IDs. |
| `GoogleVideosAsync` | GET / POST `/v2/google/videos` | Scrape video results from Google Videos search including YouTube, Reddit, and other video platforms, with location and language support. |
| `GoogleadstransparencyAdAsync` | GET / POST `/v2/googleadstransparency/ad` | Get one Google Ads Transparency creative by URL: dates, impressions, platforms, regions, and the text read from the preview image (200 cred… |
| `GoogleadstransparencySearchAsync` | GET / POST `/v2/googleadstransparency/search` | Search the Google Ads Transparency Center by domain, advertiser, region, format, platform, and date. Returns creative cards and pagination… |
| `GraingerProductAsync` | GET / POST `/v2/grainger/product` | Get a Grainger US or Canada product page: SKU, brand, price, images, description and specs via browser rendering. |
| `GraingerSearchAsync` | GET / POST `/v2/grainger/search` | Search Grainger US or Canada by keyword, category URL or SKU. Returns product listings, category branches and suggestions via browser rende… |
| `GreenhouseJobAsync` | GET / POST `/v2/greenhouse/job` | Fetch one Greenhouse job by board/id, such as discord/8806482002, or by a job-boards.greenhouse.io job URL. |
| `GreenhouseSearchAsync` | GET / POST `/v2/greenhouse/search` | List jobs on a Greenhouse board. query is the board token, such as discord. keyword filters title and location. |
| `GristArticleAsync` | GET / POST `/v2/grist/article` | Read one Grist story: headline, byline, timestamps, and paragraphs. |
| `GristSearchAsync` | GET / POST `/v2/grist/search` | List Grist stories from the front page or a keyword. |
| `GrocerydiveArticleAsync` | GET / POST `/v2/grocerydive/article` | Read one Grocery Dive story: headline, byline, timestamps, and paragraphs. |
| `GrocerydiveSearchAsync` | GET / POST `/v2/grocerydive/search` | List Grocery Dive stories from the front page or a keyword. |
| `GsaelibraryContractAsync` | GET / POST `/v2/gsaelibrary/contract` | Read one GSA eLibrary contractor record from the contract URL returned by search. |
| `GsaelibrarySearchAsync` | GET / POST `/v2/gsaelibrary/search` | Search GSA eLibrary for schedule, SIN, and contract rows by keyword or by a full search URL. |
| `GuloggratisAdAsync` | GET / POST `/v2/guloggratis/ad` | One Guloggratis classified. query is the full ad URL from a search result. |
| `GuloggratisSearchAsync` | GET / POST `/v2/guloggratis/search` | Guloggratis classifieds search. query is a keyword such as cykel, or a results URL. page starts at 1. Guloggratis, the Danish classifieds b… |
| `GumtreeAdAsync` | GET / POST `/v2/gumtree/ad` | Read one Gumtree ad, including price, location, condition, and the published time. |
| `GumtreeSearchAsync` | GET / POST `/v2/gumtree/search` | List Gumtree classifieds for a keyword or a search URL, with price and location. |
| `HaaretzArticleAsync` | GET / POST `/v2/haaretz/article` | Read one Haaretz story: headline, byline, timestamps, and paragraphs. |
| `HaaretzSearchAsync` | GET / POST `/v2/haaretz/search` | List Haaretz stories from the front page, a section URL, or a keyword. |
| `HackernewsItemAsync` | GET / POST `/v2/hackernews/item` | Fetch one Hacker News story or comment by numeric id or item URL. |
| `HackernewsSearchAsync` | GET / POST `/v2/hackernews/search` | Search Hacker News stories by keyword, or read the front page at news.ycombinator.com. |
| `HackernewsUserAsync` | GET / POST `/v2/hackernews/user` | Fetch one Hacker News profile by username or profile URL. |
| `HealthcarediveArticleAsync` | GET / POST `/v2/healthcaredive/article` | Read one Healthcare Dive story: headline, byline, timestamps, and paragraphs. |
| `HealthcarediveSearchAsync` | GET / POST `/v2/healthcaredive/search` | List Healthcare Dive stories from the front page or a keyword. |
| `HermesProductAsync` | GET / POST `/v2/hermes/product` | Read a Hermès product page. |
| `HindustantimesArticleAsync` | GET / POST `/v2/hindustantimes/article` | Read one Hindustan Times story: headline, byline, timestamps, and paragraphs. |
| `HindustantimesSearchAsync` | GET / POST `/v2/hindustantimes/search` | List Hindustan Times stories from the front page, a section URL, or a keyword. |
| `HmProductAsync` | GET / POST `/v2/hm/product` | Read an H&M product, including the selling price, colors, and sizes in stock. |
| `HmSearchAsync` | GET / POST `/v2/hm/search` | Search H&M by keyword and return product cards with the current selling price. |
| `HollywoodreporterArticleAsync` | GET / POST `/v2/hollywoodreporter/article` | Read one The Hollywood Reporter story: headline, byline, timestamps, and paragraphs. |
| `HollywoodreporterSearchAsync` | GET / POST `/v2/hollywoodreporter/search` | List The Hollywood Reporter stories from the front page or a keyword. |
| `HomestraAdAsync` | GET / POST `/v2/homestra/ad` | Retrieve detailed property listing data from Homestra, including price, size, location, features, photos, and nearby properties. |
| `HomestraSearchAsync` | GET / POST `/v2/homestra/search` | Search Homestra property listings using a direct search URL with filters, returning structured results with prices, sizes, locations, and p… |
| `HousingwireArticleAsync` | GET / POST `/v2/housingwire/article` | Read one HousingWire story: headline, byline, timestamps, and paragraphs. |
| `HousingwireSearchAsync` | GET / POST `/v2/housingwire/search` | List HousingWire stories from the front page or a keyword. |
| `HrdiveArticleAsync` | GET / POST `/v2/hrdive/article` | Read one HR Dive story: headline, byline, timestamps, and paragraphs. |
| `HrdiveSearchAsync` | GET / POST `/v2/hrdive/search` | List HR Dive stories from the front page or a keyword. |
| `HuffpostArticleAsync` | GET / POST `/v2/huffpost/article` | Read one HuffPost story: headline, byline, timestamps, and paragraphs. |
| `HuffpostSearchAsync` | GET / POST `/v2/huffpost/search` | List HuffPost stories from the front page or a keyword. |
| `HuggingfaceModelAsync` | GET / POST `/v2/huggingface/model` | Read one public Hugging Face model by an id such as google-bert/bert-base-uncased. |
| `HuggingfaceSearchAsync` | GET / POST `/v2/huggingface/search` | Search the public Hugging Face models API by keyword and follow pagination.next to the next cursor page. |
| `HuutoAdAsync` | GET / POST `/v2/huuto/ad` | One Huuto ad. query is the full /kohteet/ URL from search. |
| `HuutoSearchAsync` | GET / POST `/v2/huuto/search` | Auctions and buy-now ads on huuto.net. query is a keyword such as kirja, or a full search URL. page starts at 1. |
| `IdealistaPropertyAsync` | GET / POST `/v2/idealista/property` | Extract full property details from an Idealista listing URL, including price, specs, photos by room, features, energy rating, and advertise… |
| `IdealistaProvincesAsync` | GET / POST `/v2/idealista/provinces` | List the 50 Spanish provinces Idealista shows for homes for sale. Each row includes the sale search URL to pass as query to Idealista Searc… |
| `IdealistaSearchAsync` | GET / POST `/v2/idealista/search` | Search Idealista listings from a search URL and retrieve prices, specs, photos, agency info, and pagination. Pass a province URL from /v2/i… |
| `IdealoProductAsync` | GET / POST `/v2/idealo/product` | Get an Idealo product from Spain, France, or Germany. URL or product id. Offers, shipping, specs, and images via WebUnlocker (300 credits). |
| `IdealoSearchAsync` | GET / POST `/v2/idealo/search` | Search Idealo Spain, France, and Germany. Keyword or search URL. Prices, shipping, ratings, and pagination via WebUnlocker (300 credits). |
| `IgnArticleAsync` | GET / POST `/v2/ign/article` | Read one IGN story: headline, byline, timestamps, and paragraphs. |
| `IgnSearchAsync` | GET / POST `/v2/ign/search` | List IGN stories from the front page or a keyword. |
| `IkeaProductAsync` | GET / POST `/v2/ikea/product` | Extract full IKEA product details from a product URL, including price, gallery, variants, dimensions, and breadcrumb. |
| `IkeaSearchAsync` | GET / POST `/v2/ikea/search` | Search IKEA products from a search URL and retrieve prices, ratings, dimensions, images, and pagination. |
| `Immobilienscout24PropertyAsync` | GET / POST `/v2/immobilienscout24/property` | Read one ImmobilienScout24 expose by URL or numeric id. You get cold rent or purchase price, address, and area. |
| `Immobilienscout24SearchAsync` | GET / POST `/v2/immobilienscout24/search` | Search ImmobilienScout24 by region and property type. real_estate_type covers rent, buy, house, and land. Page with pagenumber. |
| `Immoscout24chSearchAsync` | GET / POST `/v2/immoscout24ch/search` | Search ImmoScout24.ch listings by city or search URL and retrieve the CHF price, rooms, living area, and address. Property pages are not av… |
| `ImmoweltPropertyAsync` | GET / POST `/v2/immowelt/property` | Extract full property details from an Immowelt listing URL, including price, specs, photo gallery, energy certificate, location, and contac… |
| `ImmoweltSearchAsync` | GET / POST `/v2/immowelt/search` | Search Immowelt listings from a search URL and retrieve prices, specs, photos, agency info, and pagination. |
| `ImoveiswebPropertyAsync` | GET / POST `/v2/imoveisweb/property` | Read one Imobiliária Aquários listing from its imoveisweb.com.br URL. price_display is rebuilt from the asking amount. |
| `ImoveiswebSearchAsync` | GET / POST `/v2/imoveisweb/search` | Search the Imobiliária Aquários catalog on imoveisweb.com.br. Pass a catalog name such as casas. price_display is rebuilt from the asking a… |
| `IndeedCompanyInfoAsync` | GET / POST `/v2/indeed/company/info` | Indeed Company Info API. Full employer profile by slug or URL. Browser rendering returns headcount, revenue, industry and FAQ or review blo… |
| `IndeedCompanySearchAsync` | GET / POST `/v2/indeed/company/search` | Indeed Company Search API. Search fr.indeed.com employer profiles by keyword or URL. Browser rendering returns ratings, industry and profil… |
| `IndeedJobInfoAsync` | GET / POST `/v2/indeed/job/info` | Indeed Job Info API. Fetch a full job posting by viewjob URL, sponsored click URL or job key. Browser rendering returns description and str… |
| `IndeedJobSalaryAsync` | GET / POST `/v2/indeed/job/salary` | Indeed Job Salary API. Career salary aggregates by job title slug or URL. Browser rendering returns median, percentiles and top paying citi… |
| `IndeedJobSearchAsync` | GET / POST `/v2/indeed/job/search` | Indeed Job Search API. Search fr.indeed.com job listings by keyword or URL. Browser rendering returns cards with salary snippets and pagina… |
| `IndependentArticleAsync` | GET / POST `/v2/independent/article` | Read one The Independent story: headline, byline, timestamps, and paragraphs. |
| `IndependentSearchAsync` | GET / POST `/v2/independent/search` | List The Independent stories from the front page, a section URL, or a keyword. |
| `IndiehackersProductAsync` | GET / POST `/v2/indiehackers/product` | Fetch one Indie Hackers product, including tagline, website, revenue, founders, and milestones. |
| `IndiehackersSearchAsync` | GET / POST `/v2/indiehackers/search` | Search Indie Hackers products by keyword or slug, or list the public product directory. |
| `InetProductAsync` | GET / POST `/v2/inet/product` | Read one Inet.se product by article number or URL, including SEK price, specs, and warehouse stock. |
| `InetSearchAsync` | GET / POST `/v2/inet/search` | Search Inet.se by keyword or category. Prices are inc-VAT SEK, with the next page URL when more results exist. |
| `InkstickArticleAsync` | GET / POST `/v2/inkstick/article` | Read one Inkstick story: headline, byline, timestamps, and paragraphs. |
| `InkstickSearchAsync` | GET / POST `/v2/inkstick/search` | List Inkstick stories from the front page or a keyword. |
| `InmanArticleAsync` | GET / POST `/v2/inman/article` | Read one Inman story: headline, byline, timestamps, and paragraphs. |
| `InmanSearchAsync` | GET / POST `/v2/inman/search` | List Inman stories from the front page or a keyword. |
| `Inmuebles24AdAsync` | GET / POST `/v2/inmuebles24/ad` | Read one Inmuebles24 listing from its URL. Returns the price, the covered area, the address and the full listing text. |
| `Inmuebles24SearchAsync` | GET / POST `/v2/inmuebles24/search` | Search Inmuebles24 listings by place or results URL. Returns price, location, area and pagination. |
| `InsideclimatenewsArticleAsync` | GET / POST `/v2/insideclimatenews/article` | Read one Inside Climate News story: headline, byline, timestamps, and paragraphs. |
| `InsideclimatenewsSearchAsync` | GET / POST `/v2/insideclimatenews/search` | List Inside Climate News stories from the front page or a keyword. |
| `InstagramPostInfoAsync` | GET / POST `/v2/instagram/post/info` | Monitor competitors and market trends by scraping Instagram posts for valuable data. |
| `InstagramUserInfoAsync` | GET / POST `/v2/instagram/user/info` | Gather user insights efficiently from Instagram for targeted marketing strategies. |
| `IntermarcheProductAsync` | GET / POST `/v2/intermarche/product` | Read one Intermarché product for a chosen store. Pass an EAN or a product URL plus the shop id. |
| `IntermarcheSearchAsync` | GET / POST `/v2/intermarche/search` | Search Intermarché groceries for one store. Pass a keyword and the shop id from the store finder, then page the aisle. |
| `IntersportProductAsync` | GET / POST `/v2/intersport/product` | Read one Intersport product from its URL. You get price, brand, and the product details. |
| `IntersportSearchAsync` | GET / POST `/v2/intersport/search` | Search Intersport by keyword and page the sports grid. Cards include title, price, and product link. |
| `JameseditionPropertyAsync` | GET / POST `/v2/jamesedition/property` | Read one JamesEdition listing from its URL. |
| `JameseditionSearchAsync` | GET / POST `/v2/jamesedition/search` | Search JamesEdition luxury homes by keyword or by a results URL. |
| `JeuneafriqueArticleAsync` | GET / POST `/v2/jeuneafrique/article` | Read one Jeune Afrique story: headline, byline, timestamps, and paragraphs. |
| `JeuneafriqueSearchAsync` | GET / POST `/v2/jeuneafrique/search` | List Jeune Afrique stories from the front page, a section URL, or a keyword. |
| `JeuxvideoArticleAsync` | GET / POST `/v2/jeuxvideo/article` | Read one Jeuxvideo.com story: headline, byline, timestamps, and paragraphs. |
| `JeuxvideoSearchAsync` | GET / POST `/v2/jeuxvideo/search` | List Jeuxvideo.com stories from the front page or a keyword. |
| `JobsAsync` | GET `/v1/jobs/{id}` | Poll the status, progress (0–100) and result of a job started with is_async=true. |
| `JofogasAdAsync` | GET / POST `/v2/jofogas/ad` | Read one Jófogás ad, including its price, location, date, description, images, and seller. |
| `JofogasSearchAsync` | GET / POST `/v2/jofogas/search` | List Jófogás classifieds for a keyword or a search URL, with price, location, and the date the card publishes. |
| `JoybuyProductAsync` | GET / POST `/v2/joybuy/product` | Extract one Joybuy product from its URL or SKU: price, currency, stock, images, GTIN, categories, specifications and delivery. |
| `JoybuySearchAsync` | GET / POST `/v2/joybuy/search` | Search Joybuy product cards from a keyword or a search URL. Returns the SKU, URL, price, currency, brand, stock, rating and pagination. |
| `KffhealthnewsArticleAsync` | GET / POST `/v2/kffhealthnews/article` | Read one KFF Health News story: headline, byline, timestamps, and paragraphs. |
| `KffhealthnewsSearchAsync` | GET / POST `/v2/kffhealthnews/search` | List KFF Health News stories from the front page or a keyword. |
| `KickUserInfoAsync` | GET / POST `/v2/kick/user/info` | Retrieve complete public channel data from Kick including streamer profile, follower count, live status, and recent categories. |
| `KijijiAdAsync` | GET / POST `/v2/kijiji/ad` | Read one Kijiji ad from its id or URL. You get the asking price, the title, and the city. |
| `KijijiSearchAsync` | GET / POST `/v2/kijiji/search` | Search Kijiji with a results URL or a city and category. Language can be English or French. Page through classified ads. |
| `KleinanzeigenAdAsync` | GET / POST `/v2/kleinanzeigen/ad` | Read one Kleinanzeigen ad, including its price, location, date, description, images, and seller. |
| `KleinanzeigenSearchAsync` | GET / POST `/v2/kleinanzeigen/search` | List Kleinanzeigen classifieds for a keyword or a search URL, with price, location, and the date the card shows. |
| `KomplettProductAsync` | GET / POST `/v2/komplett/product` | One product on komplett.no. query is the full product URL. Prices stay in NOK. iPhone 18 Pro 256GB burgundy is 15990 NOK, displayed 15 990,… |
| `KomplettSearchAsync` | GET / POST `/v2/komplett/search` | Search komplett.no. query is a keyword such as iphone, or a full search URL. Prices stay in NOK. |
| `KoreaheraldArticleAsync` | GET / POST `/v2/koreaherald/article` | Read one The Korea Herald story: headline, byline, timestamps, and paragraphs. |
| `KoreaheraldSearchAsync` | GET / POST `/v2/koreaherald/search` | List The Korea Herald stories from the front page, a section URL, or a keyword. |
| `KotakuArticleAsync` | GET / POST `/v2/kotaku/article` | Read one Kotaku story: headline, byline, timestamps, and paragraphs. |
| `KotakuSearchAsync` | GET / POST `/v2/kotaku/search` | List Kotaku stories from the front page or a keyword. |
| `KrebsArticleAsync` | GET / POST `/v2/krebs/article` | Read one Krebs on Security story: headline, byline, timestamps, and paragraphs. |
| `KrebsSearchAsync` | GET / POST `/v2/krebs/search` | List Krebs on Security stories from the front page or a keyword. |
| `KrogerProductAsync` | GET / POST `/v2/kroger/product` | Read one Kroger product by UPC. The sheet uses the same default store as search. You get the shelf price and the previous price when Kroger… |
| `KrogerSearchAsync` | GET / POST `/v2/kroger/search` | Search Kroger groceries by keyword and page the results. Prices come from the default pickup store returned in the response. A location id… |
| `LacroixArticleAsync` | GET / POST `/v2/lacroix/article` | Read one La Croix story: headline, byline, timestamps, and paragraphs. |
| `LacroixSearchAsync` | GET / POST `/v2/lacroix/search` | List La Croix stories from the front page or a keyword. |
| `LamudiAdAsync` | GET / POST `/v2/lamudi/ad` | Get a full Lamudi listing by URL: price, area, amenities, coordinates, images, and agent (browser rendering, 200 credits). |
| `LamudiSearchAsync` | GET / POST `/v2/lamudi/search` | Search Lamudi Philippines and Indonesia listings. Pass a search URL in query, or use location and filters. Prices, area, rooms, coordinates… |
| `LatimesArticleAsync` | GET / POST `/v2/latimes/article` | Read one Los Angeles Times story: headline, byline, timestamps, and paragraphs. |
| `LatimesSearchAsync` | GET / POST `/v2/latimes/search` | List Los Angeles Times stories from the front page, a section URL, or a keyword. |
| `LaunchingnextSearchAsync` | GET / POST `/v2/launchingnext/search` | List Launching Next startups from a topic keyword or a listing page URL. |
| `LaunchingnextStartupAsync` | GET / POST `/v2/launchingnext/startup` | Fetch one Launching Next startup, including tagline, website, publish date, and screenshots. |
| `LeboncoinAdAsync` | GET / POST `/v2/leboncoin/ad` | Extract full details from a Leboncoin ad including price, location, attributes, seller info, and images. Returns structured JSON by default… |
| `LeboncoinSearchAsync` | GET / POST `/v2/leboncoin/search` | Scrape Leboncoin search results or category pages by URL, returning paginated listings with price, location, and attributes. Returns struct… |
| `LeboncoinSearchApiAsync` | POST `/v2/leboncoin/search_api` | Search Leboncoin listings via structured POST API with advanced filters for category, location, price range, seller type, and sorting. |
| `LefigaroArticleAsync` | GET / POST `/v2/lefigaro/article` | Read one Le Figaro story: headline, byline, timestamps, and paragraphs. |
| `LefigaroSearchAsync` | GET / POST `/v2/lefigaro/search` | List Le Figaro stories from the front page, a section URL, or a keyword. |
| `LegoProductAsync` | GET / POST `/v2/lego/product` | Read a LEGO set on www.lego.com, including the selling price and whether it can be added to the cart. |
| `LegoSearchAsync` | GET / POST `/v2/lego/search` | Search a LEGO shop on www.lego.com and return set cards with the selling price. |
| `LemondeArticleAsync` | GET / POST `/v2/lemonde/article` | Read one Le Monde story: headline, byline, timestamps, and paragraphs. |
| `LemondeSearchAsync` | GET / POST `/v2/lemonde/search` | List Le Monde stories from the front page, a section URL, or a keyword. |
| `LenovoProductAsync` | GET / POST `/v2/lenovo/product` | Extract a Lenovo product page by URL: id, name, price, currency, availability, images, and description (browser rendering, 200 credits). |
| `LenovoSearchAsync` | GET / POST `/v2/lenovo/search` | Search Lenovo products by keyword or listing URL. Returns product id, price, currency, series, and availability via browser rendering (200… |
| `LeparisienArticleAsync` | GET / POST `/v2/leparisien/article` | Read one Le Parisien story: headline, byline, timestamps, and paragraphs. |
| `LeparisienSearchAsync` | GET / POST `/v2/leparisien/search` | List Le Parisien stories from the front page or a keyword. |
| `LequipeArticleAsync` | GET / POST `/v2/lequipe/article` | Read one L'Équipe story: headline, byline, timestamps, and paragraphs. |
| `LequipeSearchAsync` | GET / POST `/v2/lequipe/search` | List L'Équipe stories from the front page, a section URL, or a keyword. |
| `LeroymerlinProductAsync` | GET / POST `/v2/leroymerlin/product` | Live Leroy Merlin product detail for France and Romania from a URL or identifier: offers, currency, images, features and store context. |
| `LeroymerlinSearchAsync` | GET / POST `/v2/leroymerlin/search` | Live Leroy Merlin search across France and Romania: title, URL, price, currency, brand, seller, rating and pagination. |
| `LesechosArticleAsync` | GET / POST `/v2/lesechos/article` | Read one Les Echos story: headline, byline, timestamps, and paragraphs. |
| `LesechosSearchAsync` | GET / POST `/v2/lesechos/search` | List Les Echos stories from the front page, a section URL, or a keyword. |
| `LexpressArticleAsync` | GET / POST `/v2/lexpress/article` | Read one L'Express story: headline, byline, timestamps, and paragraphs. |
| `LexpressSearchAsync` | GET / POST `/v2/lexpress/search` | List L'Express stories from the front page or a keyword. |
| `LidlProductAsync` | GET / POST `/v2/lidl/product` | Lidl Product API: fetch full product page data from a Lidl URL or ERP id. Returns pricing, images, description, availability and category v… |
| `LidlSearchAsync` | GET / POST `/v2/lidl/search` | Lidl Search API: search product listings by keyword or URL across Lidl online shops in 27 countries. Parses Nuxt SSR payload from HTML; ret… |
| `LinkedinCompanyInfoAsync` | GET / POST `/v2/linkedin/company/info` | LinkedIn Company Info API. Fetch firmographics by LinkedIn slug, URL, company ID, or reverse domain lookup (guideflow.com). Industry, headc… |
| `LinkedinJobCountAsync` | GET / POST `/v2/linkedin/job/count` | Obtain real-time job counts on LinkedIn by industry, region, and role for strategic planning. |
| `LinkedinJobInfoAsync` | GET / POST `/v2/linkedin/job/info` | Dive into LinkedIn job data and trends for in-depth labor market insights. |
| `LinkedinJobSearchAsync` | GET / POST `/v2/linkedin/job/search` | Experience advanced job data extraction from LinkedIn, enhancing your recruitment strategy. |
| `LinkedinJobSuggestAsync` | GET / POST `/v2/linkedin/job/suggest` | Get personalized job suggestions based on keywords or locations to streamline your job search. |
| `LinkedinPostInfoAsync` | GET / POST `/v2/linkedin/post/info` | Simplify LinkedIn post retrieval with our efficient API for enhanced content analysis. |
| `LinkedinProductInfoAsync` | GET / POST `/v2/linkedin/product/info` | Gain competitive insights with detailed LinkedIn product information for strategic advantage. |
| `LinkedinProfileInfoAsync` | GET / POST `/v2/linkedin/profile/info` | Streamline recruitment and business development by extracting valuable LinkedIn profile insights. |
| `LinkedinadlibraryAdAsync` | GET / POST `/v2/linkedinadlibrary/ad` | Get one LinkedIn Ad Library creative by URL or id: copy, CTA, payer, impressions, and targeting (200 credits). |
| `LinkedinadlibrarySearchAsync` | GET / POST `/v2/linkedinadlibrary/search` | Search the LinkedIn Ad Library by advertiser, keyword, country, and date. Returns ad cards and pagination (200 credits). |
| `LobsArticleAsync` | GET / POST `/v2/lobs/article` | Read one L'Obs story: headline, byline, timestamps, and paragraphs. |
| `LobsSearchAsync` | GET / POST `/v2/lobs/search` | List L'Obs stories from the front page or a keyword. |
| `LoopnetPropertyAsync` | GET / POST `/v2/loopnet/property` | Read one LoopNet commercial listing from its URL. |
| `LoopnetSearchAsync` | GET / POST `/v2/loopnet/search` | Search LoopNet commercial listings by city or by a results URL. |
| `MacysProductAsync` | GET / POST `/v2/macys/product` | Read a Macy's product from its URL or numeric id. |
| `MacysSearchAsync` | GET / POST `/v2/macys/search` | Search Macy's by keyword or a macys.com URL. |
| `MaerskTrackingAsync` | GET / POST `/v2/maersk/tracking` | Track a Maersk container or BOL: origin, destination, current milestone and full transport-plan events via browser rendering. |
| `MangoProductAsync` | GET / POST `/v2/mango/product` | Fetch a Mango product by URL, including the selling price and sizes in stock. |
| `MangoSearchAsync` | GET / POST `/v2/mango/search` | Search Mango by keyword and return product cards with the current selling price. |
| `ManomanoProductAsync` | GET / POST `/v2/manomano/product` | Read a ManoMano product URL. The body is the product page: brand and seller are objects, and the current price is price.primary_price.amoun… |
| `ManomanoProductOfferAsync` | GET / POST `/v2/manomano/product/offer` | List the other sellers for a ManoMano product id. Each offer adds price and price_display on top of the site offer. |
| `ManomanoSearchAsync` | GET / POST `/v2/manomano/search` | Read a ManoMano category URL or keyword. Each card keeps the site fields and adds prices.main, brand_name, and image_fullpath. pagination.n… |
| `MarianneArticleAsync` | GET / POST `/v2/marianne/article` | Read one Marianne story: headline, byline, timestamps, and paragraphs. |
| `MarianneSearchAsync` | GET / POST `/v2/marianne/search` | List Marianne stories from the front page or a keyword. |
| `MarketingdiveArticleAsync` | GET / POST `/v2/marketingdive/article` | Read one Marketing Dive story: headline, byline, timestamps, and paragraphs. |
| `MarketingdiveSearchAsync` | GET / POST `/v2/marketingdive/search` | List Marketing Dive stories from the front page or a keyword. |
| `MarktplaatsAdAsync` | GET / POST `/v2/marktplaats/ad` | Fetch one Marktplaats ad as a flat object, with price, location, and the posted date when the page publishes it. |
| `MarktplaatsSearchAsync` | GET / POST `/v2/marktplaats/search` | List Marktplaats classifieds for a keyword or a search URL, with price, location, and the calendar date when the card prints one. |
| `MascusAdAsync` | GET / POST `/v2/mascus/ad` | Get full details for a Mascus used equipment listing: specs, price, seller and description. |
| `MascusSearchAsync` | GET / POST `/v2/mascus/search` | Search used equipment listings on Mascus from a category URL, with pagination that keeps country and category filters. |
| `MediamarktProductAsync` | GET / POST `/v2/mediamarkt/product` | Read one MediaMarkt product by id or product URL, in the region you choose. You get price, currency, EAN, and availability. |
| `MediamarktSearchAsync` | GET / POST `/v2/mediamarkt/search` | Search a MediaMarkt shop by keyword. Set region for Switzerland, Germany, Austria, and the other MediaMarktSaturn countries, then page the… |
| `MekonomenProductAsync` | GET / POST `/v2/mekonomen/product` | One car part from mekonomen.se. query is the full product URL. Prices stay in Swedish kronor. |
| `MekonomenSearchAsync` | GET / POST `/v2/mekonomen/search` | Car parts and accessories on mekonomen.se. query is a parts keyword such as oljefilter, or a full results URL. page starts at 1. |
| `MercariItemAsync` | GET / POST `/v2/mercari/item` | Retrieve one Mercari listing, including title, price, currency, photos, and the storefront region. |
| `MercariSearchAsync` | GET / POST `/v2/mercari/search` | Search Mercari listings and return titles, prices, photos, and the next page token. |
| `MicrolaunchProductAsync` | GET / POST `/v2/microlaunch/product` | Fetch one Microlaunch launch by URL or slug. |
| `MicrolaunchSearchAsync` | GET / POST `/v2/microlaunch/search` | Search Microlaunch launches by keyword or by a tag or listing URL. |
| `MicromaniaProductAsync` | GET / POST `/v2/micromania/product` | Read one Micromania product from its URL or product id. You get the price, brand, EAN, platform, and stock. |
| `MicromaniaSearchAsync` | GET / POST `/v2/micromania/search` | Search Micromania for a keyword or a Search-Show URL. Each card has the product id, name, brand, EAN, price, and stock. |
| `MilanunciosSearchAsync` | GET / POST `/v2/milanuncios/search` | List Milanuncios classifieds for a keyword or a search URL, with price, location, and the published date. |
| `MobileAdAsync` | GET / POST `/v2/mobile/ad` | Mobile Ad API. Fetch full car listing data from a mobile.de ad URL or numeric id. Returns pricing, specs, images and features via webunlock… |
| `MobileSearchAsync` | GET / POST `/v2/mobile/search` | Mobile Search API. Same mobile.de inventory for every locale. locale sets the language label and ad links, not which cars are returned. (30… |
| `MongabayArticleAsync` | GET / POST `/v2/mongabay/article` | Read one Mongabay story: headline, byline, timestamps, and paragraphs. |
| `MongabaySearchAsync` | GET / POST `/v2/mongabay/search` | List Mongabay stories from the front page or a keyword. |
| `MoreleProductAsync` | GET / POST `/v2/morele/product` | Read one morele.net product page. Flat JSON with PLN price, EAN, specs, and availability. |
| `MoreleSearchAsync` | GET / POST `/v2/morele/search` | Search morele.net by keyword or search URL. Returns product cards with PLN prices and pagination. |
| `MotherjonesArticleAsync` | GET / POST `/v2/motherjones/article` | Read one Mother Jones story: headline, byline, timestamps, and paragraphs. |
| `MotherjonesSearchAsync` | GET / POST `/v2/motherjones/search` | List Mother Jones stories from the front page or a keyword. |
| `Motor1ArticleAsync` | GET / POST `/v2/motor1/article` | Read one Motor1 story: headline, byline, timestamps, and paragraphs. |
| `Motor1SearchAsync` | GET / POST `/v2/motor1/search` | List Motor1 stories from the front page or a keyword. |
| `MrbricolageSuggestAsync` | GET / POST `/v2/mrbricolage/suggest` | Live Mr.Bricolage product suggestions for a search keyword or EAN, including title, URL, image, price and currency. |
| `MscSearchAsync` | GET / POST `/v2/msc/search` | Search MSC sailings on the country sites. locale selects the market. An empty query opens that market's search. A full URL must stay on the… |
| `MyntraProductAsync` | GET / POST `/v2/myntra/product` | Read one Myntra product, including selling price, MRP, and the printed discount label. |
| `MyntraSearchAsync` | GET / POST `/v2/myntra/search` | List Myntra products for a keyword or a search URL, with price and the printed discount label. |
| `NationalmortgagenewsArticleAsync` | GET / POST `/v2/nationalmortgagenews/article` | Read one National Mortgage News story: headline, byline, timestamps, and paragraphs. |
| `NationalmortgagenewsSearchAsync` | GET / POST `/v2/nationalmortgagenews/search` | List National Mortgage News stories from the front page or a keyword. |
| `NbcnewsArticleAsync` | GET / POST `/v2/nbcnews/article` | Read one NBC News story: headline, byline, timestamps, and paragraphs. |
| `NbcnewsSearchAsync` | GET / POST `/v2/nbcnews/search` | List NBC News stories from the front page, a section URL, or a keyword. |
| `NeweggProductAsync` | GET / POST `/v2/newegg/product` | Read a Newegg product from an item number, catalog id, or URL. Returns price, specs, images, and seller. |
| `NeweggSearchAsync` | GET / POST `/v2/newegg/search` | Search Newegg by keyword or search URL. Returns item numbers, dollar prices, stock, and pagination. |
| `News24ArticleAsync` | GET / POST `/v2/news24/article` | Read one News24 story: headline, byline, timestamps, and paragraphs. |
| `News24SearchAsync` | GET / POST `/v2/news24/search` | List News24 stories from the front page, a section URL, or a keyword. |
| `NewsweekArticleAsync` | GET / POST `/v2/newsweek/article` | Read one Newsweek story: headline, byline, timestamps, and paragraphs. |
| `NewsweekSearchAsync` | GET / POST `/v2/newsweek/search` | List Newsweek stories from the front page or a keyword. |
| `NikeProductAsync` | GET / POST `/v2/nike/product` | Read a Nike product page. |
| `NorthdataCompanyAsync` | GET / POST `/v2/northdata/company` | North Data company profile: register, address, financials and history (100 credits). |
| `NorthdataSearchAsync` | GET / POST `/v2/northdata/search` | Search North Data companies and people by name. Returns suggestion cards and pagination (100 credits). |
| `NosArticleAsync` | GET / POST `/v2/nos/article` | Read one NOS story: headline, byline, timestamps, and paragraphs. |
| `NosSearchAsync` | GET / POST `/v2/nos/search` | List NOS stories from the front page, a section URL, or a keyword. |
| `NovethicArticleAsync` | GET / POST `/v2/novethic/article` | Read one Novethic story: headline, byline, timestamps, and paragraphs. |
| `NovethicSearchAsync` | GET / POST `/v2/novethic/search` | List Novethic stories from the front page or a keyword. |
| `NpiProviderAsync` | GET / POST `/v2/npi/provider` | Fetch one NPPES provider or organization by 10-digit NPI or provider-view URL, including addresses and taxonomies. |
| `NpiSearchAsync` | GET / POST `/v2/npi/search` | Search the NPPES NPI registry by person name, organization, or 10-digit NPI. With NPI-2, a text query is the organization name. total_resul… |
| `NprArticleAsync` | GET / POST `/v2/npr/article` | Read one NPR story: headline, byline, timestamps, and paragraphs. |
| `NprSearchAsync` | GET / POST `/v2/npr/search` | List NPR stories from the front page or a keyword. |
| `NypostArticleAsync` | GET / POST `/v2/nypost/article` | Read one New York Post story: headline, byline, timestamps, and paragraphs. |
| `NypostSearchAsync` | GET / POST `/v2/nypost/search` | List New York Post stories from the front page, a section URL, or a keyword. |
| `OceanioSearchAsync` | GET / POST `/v2/oceanio/search` | Search Ocean.io by domain or company name to find the matching company, similar companies, contacts, and people. |
| `OfferupSearchAsync` | GET / POST `/v2/offerup/search` | List OfferUp classifieds for a keyword or a search URL, with price and location. |
| `OlxAdAsync` | GET / POST `/v2/olx/ad` | Read one OLX ad from its URL, including OLX Brazil. You get the price, the location, the seller, the attributes, and the Entrega Fácil and… |
| `OlxSearchAsync` | GET / POST `/v2/olx/search` | Search OLX by keyword in Brazil or seven other countries. Set region=br for OLX Brazil in reais, sort by newest, filter by price, Entrega F… |
| `OpenhuntsProductAsync` | GET / POST `/v2/openhunts/product` | Fetch one OpenHunts launch, including tagline, pricing, categories, platforms, and website. |
| `OpenhuntsSearchAsync` | GET / POST `/v2/openhunts/search` | List OpenHunts launches for the current week, a category page, trending, or a keyword. |
| `OpistoProductAsync` | GET / POST `/v2/opisto/product` | Extract one Opisto used part from its URL or id. Omitting region opens the French page. Pass es or it to open the same id on Spain or Italy. |
| `OpistoSearchAsync` | GET / POST `/v2/opisto/search` | Search Opisto used auto parts by keyword or search URL. Omitting region uses the French storefront. Pass es or it for Spain or Italy. |
| `OscaroProductAsync` | GET / POST `/v2/oscaro/product` | Oscaro Product API. Fetch full auto parts product data from an Oscaro product URL. Returns pricing, brand, reference, images and availabili… |
| `OscaroSearchAsync` | GET / POST `/v2/oscaro/search` | Oscaro Search API. Search auto parts by keyword, search URL or category listing on oscaro.com, oscaro.es and oscaro.pt. Returns prices and… |
| `OuestfranceArticleAsync` | GET / POST `/v2/ouestfrance/article` | Read one Ouest-France story: headline, byline, timestamps, and paragraphs. |
| `OuestfranceSearchAsync` | GET / POST `/v2/ouestfrance/search` | List Ouest-France stories from the front page, a section URL, or a keyword. |
| `OvokoAdAsync` | GET / POST `/v2/ovoko/ad` | Extract an Ovoko or RRR.lt used-part listing from its URL: price, currency, stock status, images, warranty, OEM codes, donor vehicle and se… |
| `OvokoSearchAsync` | GET / POST `/v2/ovoko/search` | Search Ovoko and RRR.lt used auto parts by OEM number or keywords from a search URL: listing SKU, URL, price, currency, OEM codes, seller,… |
| `OwlerCompanyInfoAsync` | GET / POST `/v2/owler/company/info` | Retrieve detailed company intelligence from Owler, including revenue, employee count, CEO info, competitors, funding, and industry sectors. |
| `OwlerSearchAsync` | GET / POST `/v2/owler/search` | Search for companies on Owler by name or keyword, returning a list of matching companies with slugs, logos, domains, and profile URLs. |
| `PagesjaunesPageInfoAsync` | GET / POST `/v2/pagesjaunes/page/info` | Retrieve detailed business information from a PagesJaunes page, including contact details, opening hours, services, payment methods, and SI… |
| `PagesjaunesSearchAsync` | GET / POST `/v2/pagesjaunes/search` | Search PagesJaunes for French local businesses by category and location, returning paginated results with contact details and ratings. |
| `PatreonProfileInfoAsync` | GET / POST `/v2/patreon/profile/info` | Retrieve a Patreon creator profile with patron counts, membership tiers, campaign summary, and creator metadata. |
| `PatreonSearchAsync` | GET / POST `/v2/patreon/search` | Search Patreon creators by keyword and retrieve campaign cards with patron counts, post counts, and profile URLs. |
| `PcgamerArticleAsync` | GET / POST `/v2/pcgamer/article` | Read one PC Gamer story: headline, byline, timestamps, and paragraphs. |
| `PcgamerSearchAsync` | GET / POST `/v2/pcgamer/search` | List PC Gamer stories from the front page or a keyword. |
| `PeerlistLaunchAsync` | GET / POST `/v2/peerlist/launch` | Fetch one Peerlist project from its URL, handle/project/slug, or a slug listed in the current Launchpad week. |
| `PeerlistSearchAsync` | GET / POST `/v2/peerlist/search` | List Peerlist Launchpad projects from a week URL, a category URL, or a keyword that filters the current week. |
| `PetsmartProductAsync` | GET / POST `/v2/petsmart/product` | Read one PetSmart product URL, including the selected size, dollar price, flavor, and item number. |
| `PetsmartSearchAsync` | GET / POST `/v2/petsmart/search` | Search PetSmart by keyword or search URL. Page through pet food, litter, and supplies with dollar prices. |
| `PicardProductAsync` | GET / POST `/v2/picard/product` | Picard Product API. Fetch full frozen food product data from a Picard URL or reference. Returns pricing, images, description, Nutri-Score,… |
| `PicardSearchAsync` | GET / POST `/v2/picard/search` | Picard Search API. Search frozen food listings on picard.fr by keyword or URL. Parses SFCC Search-UpdateGrid HTML; returns prices, Nutri-Sc… |
| `PinterestUserInfoAsync` | GET / POST `/v2/pinterest/user/info` | Access Pinterest user profiles and analytics for targeted marketing and audience insights. |
| `PitchbookCompanyInfoAsync` | GET / POST `/v2/pitchbook/company/info` | Get a PitchBook company profile: overview, funding, competitors and more via browser rendering. |
| `PitchbookSearchAsync` | GET / POST `/v2/pitchbook/search` | Search PitchBook for companies, news and profiles by keyword or search URL via browser rendering. |
| `PointpProductAsync` | GET / POST `/v2/pointp/product` | Point.P Product API: scrape live /p/ product pages from a full URL. Get title, images, EAN, pricing, specifications, and breadcrumbs as JSO… |
| `PointpSearchAsync` | GET / POST `/v2/pointp/search` | Point.P Search API: search by keyword or URL and get building-material listings with prices, brands, ratings, units, and pagination as JSON… |
| `PolygonArticleAsync` | GET / POST `/v2/polygon/article` | Read one Polygon story: headline, byline, timestamps, and paragraphs. |
| `PolygonSearchAsync` | GET / POST `/v2/polygon/search` | List Polygon stories from the front page or a keyword. |
| `PoshmarkProductAsync` | GET / POST `/v2/poshmark/product` | Get one Poshmark listing from its URL or listing id. |
| `PoshmarkSearchAsync` | GET / POST `/v2/poshmark/search` | List Poshmark listings for a keyword or a search URL. |
| `PrnewswireArticleAsync` | GET / POST `/v2/prnewswire/article` | Read one PR Newswire press release from its URL. |
| `PrnewswireSearchAsync` | GET / POST `/v2/prnewswire/search` | Search PR Newswire press releases by keyword or by a news-search URL. |
| `ProducthuntProductInfoAsync` | GET / POST `/v2/producthunt/product/info` | Retrieve product data from ProductHunt, including tagline, categories, screenshots, reviews rating, and social links. |
| `PropublicaArticleAsync` | GET / POST `/v2/propublica/article` | Read one ProPublica story: headline, byline, timestamps, and paragraphs. |
| `PropublicaSearchAsync` | GET / POST `/v2/propublica/search` | List ProPublica stories from the front page, a section URL, or a keyword. |
| `ProshopProductAsync` | GET / POST `/v2/proshop/product` | Read one proshop.dk product page. Flat JSON with DKK price, EAN, specs, and stock text. |
| `ProshopSearchAsync` | GET / POST `/v2/proshop/search` | Search proshop.dk by keyword or search URL. Returns product cards with DKK prices and pagination. |
| `PumaProductAsync` | GET / POST `/v2/puma/product` | Read a Puma product from France or the United States. |
| `PumaSearchAsync` | GET / POST `/v2/puma/search` | Search Puma in France or the United States. |
| `QuokaAdAsync` | GET / POST `/v2/quoka/ad` | Read one Quoka ad, including its price, location, date, description, images, and seller. |
| `QuokaSearchAsync` | GET / POST `/v2/quoka/search` | List Quoka classifieds for a keyword or a search URL, with price, location, and the date the card shows. |
| `RappiProductAsync` | GET / POST `/v2/rappi/product` | Fetch one Rappi Mexico product, including the primary store price and the other store offers. The primary price can differ from a search ca… |
| `RappiSearchAsync` | GET / POST `/v2/rappi/search` | Search Rappi Mexico on rappi.com.mx. The city resolves to Mexico City. Each row is one store offer, and next is null. |
| `RatemyprofessorsProfessorAsync` | GET / POST `/v2/ratemyprofessors/professor` | Read one Rate My Professors profile, including difficulty and would-take-again when the page shows them. |
| `RatemyprofessorsSearchAsync` | GET / POST `/v2/ratemyprofessors/search` | Search Rate My Professors by name. Cards include school, department, difficulty, and would-take-again when the card shows them. |
| `RealestatecomauSearchAsync` | GET / POST `/v2/realestatecomau/search` | Search realestate.com.au buy, rent, or sold results. A place such as Sydney, NSW defaults to homes for sale. Each card has price, address,… |
| `RealtorPropertyAsync` | GET / POST `/v2/realtor/property` | Extract full property details from a Realtor.com listing URL, including price, specs, photos, agents, features, and location data. |
| `RealtorSearchAsync` | GET / POST `/v2/realtor/search` | Search Realtor.com listings from a search URL and retrieve prices, beds, baths, sqft, photos, and property metadata. |
| `RedfinPropertyAsync` | GET / POST `/v2/redfin/property` | Read one for-sale Redfin home. Pass the url from search, which already includes the market id. The response is a flat listing, the same fie… |
| `RedfinSearchAsync` | GET / POST `/v2/redfin/search` | Search for-sale homes on Redfin from a city, neighborhood, or county link. Each listing url includes the market id to pass to the property… |
| `ReicheltProductAsync` | GET / POST `/v2/reichelt/product` | Read one reichelt.de product URL, including article number, EAN, and the euro price. |
| `ReicheltSearchAsync` | GET / POST `/v2/reichelt/search` | Search reichelt.de by keyword or category. Euro prices are rebuilt from the number, including whole-euro amounts. |
| `ReporterreArticleAsync` | GET / POST `/v2/reporterre/article` | Read one Reporterre story: headline, byline, timestamps, and paragraphs. |
| `ReporterreSearchAsync` | GET / POST `/v2/reporterre/search` | List Reporterre stories from the front page or a keyword. |
| `RepubblicaArticleAsync` | GET / POST `/v2/repubblica/article` | Read one la Repubblica story: headline, byline, timestamps, and paragraphs. |
| `RepubblicaSearchAsync` | GET / POST `/v2/repubblica/search` | List la Repubblica stories from the front page, a section URL, or a keyword. |
| `ResponsiblestatecraftArticleAsync` | GET / POST `/v2/responsiblestatecraft/article` | Read one Responsible Statecraft story: headline, byline, timestamps, and paragraphs. |
| `ResponsiblestatecraftSearchAsync` | GET / POST `/v2/responsiblestatecraft/search` | List Responsible Statecraft stories from the front page or a keyword. |
| `RestaurantdiveArticleAsync` | GET / POST `/v2/restaurantdive/article` | Read one Restaurant Dive story: headline, byline, timestamps, and paragraphs. |
| `RestaurantdiveSearchAsync` | GET / POST `/v2/restaurantdive/search` | List Restaurant Dive stories from the front page or a keyword. |
| `RetaildiveArticleAsync` | GET / POST `/v2/retaildive/article` | Read one Retail Dive story: headline, byline, timestamps, and paragraphs. |
| `RetaildiveSearchAsync` | GET / POST `/v2/retaildive/search` | List Retail Dive stories from the front page or a keyword. |
| `ReutersArticleAsync` | GET / POST `/v2/reuters/article` | Fetch one Reuters story, with the headline, dates, author, and paragraphs. |
| `ReutersSearchAsync` | GET / POST `/v2/reuters/search` | List Reuters stories for a keyword or a site-search URL, with the section and the time on the card. |
| `ReverbProductAsync` | GET / POST `/v2/reverb/product` | Reverb Product API: fetch full listing data from a Reverb URL or listing id. Returns pricing, specs, images, description and shop info via… |
| `ReverbSearchAsync` | GET / POST `/v2/reverb/search` | Reverb Search API: search music gear listings by keyword, query string or marketplace URL on Reverb. Returns prices, thumbnails and paginat… |
| `RexelProductAsync` | GET / POST `/v2/rexel/product` | Get a Rexel France product page: references, EAN, descriptions, images and specs via browser rendering. |
| `RexelSearchAsync` | GET / POST `/v2/rexel/search` | Search Rexel France by keyword, EAN or search URL. Returns product cards and pagination. |
| `RfiArticleAsync` | GET / POST `/v2/rfi/article` | Read one RFI story: headline, byline, timestamps, and paragraphs. |
| `RfiSearchAsync` | GET / POST `/v2/rfi/search` | List RFI stories from the front page or a keyword. |
| `RightmovePropertyAsync` | GET / POST `/v2/rightmove/property` | Read one Rightmove property from its URL or numeric id. The response is a flat object with price, tenure, floor area, stations, and the age… |
| `RightmoveSearchAsync` | GET / POST `/v2/rightmove/search` | Search Rightmove by a UK place name or a search URL. Each card has a numeric price, a price label rebuilt from that number, the address, th… |
| `RockpapershotgunArticleAsync` | GET / POST `/v2/rockpapershotgun/article` | Read one Rock Paper Shotgun story: headline, byline, timestamps, and paragraphs. |
| `RockpapershotgunSearchAsync` | GET / POST `/v2/rockpapershotgun/search` | List Rock Paper Shotgun stories from the front page or a keyword. |
| `RoyalcaribbeanSearchAsync` | GET / POST `/v2/royalcaribbean/search` | Search Royal Caribbean cruises in a country market and return itinerary cards with the average price per person. |
| `RsonlineProductAsync` | GET / POST `/v2/rsonline/product` | Read one RS Online UK product URL, including the RS stock number, manufacturer part, and pound price. |
| `RsonlineSearchAsync` | GET / POST `/v2/rsonline/search` | Search RS Online UK by keyword or category. Pound prices keep the amount printed on the page. |
| `RtbfArticleAsync` | GET / POST `/v2/rtbf/article` | Read one RTBF story: headline, byline, timestamps, and paragraphs. |
| `RtbfSearchAsync` | GET / POST `/v2/rtbf/search` | List RTBF stories from the front page, a section URL, or a keyword. |
| `RtsArticleAsync` | GET / POST `/v2/rts/article` | Read one RTS story: headline, byline, timestamps, and paragraphs. |
| `RtsSearchAsync` | GET / POST `/v2/rts/search` | List RTS stories from the front page, a section URL, or a keyword. |
| `RusiArticleAsync` | GET / POST `/v2/rusi/article` | Read one RUSI story: headline, byline, timestamps, and paragraphs. |
| `RusiSearchAsync` | GET / POST `/v2/rusi/search` | List RUSI stories from the front page or a keyword. |
| `SaashubAlternativesAsync` | GET / POST `/v2/saashub/alternatives` | List the alternatives SaaSHub shows for a product. |
| `SaashubProductAsync` | GET / POST `/v2/saashub/product` | Read one SaaSHub product, including its tagline, categories, features, and screenshots. |
| `SaashubSearchAsync` | GET / POST `/v2/saashub/search` | Search SaaSHub software by keyword, slug, or product URL. |
| `ScmpArticleAsync` | GET / POST `/v2/scmp/article` | Read one South China Morning Post story: headline, byline, timestamps, and paragraphs. |
| `ScmpSearchAsync` | GET / POST `/v2/scmp/search` | List South China Morning Post stories from the front page, a section URL, or a keyword. |
| `ScotusblogArticleAsync` | GET / POST `/v2/scotusblog/article` | Read one SCOTUSblog story: headline, byline, timestamps, and paragraphs. |
| `ScotusblogSearchAsync` | GET / POST `/v2/scotusblog/search` | List SCOTUSblog stories from the front page or a keyword. |
| `SecurityweekArticleAsync` | GET / POST `/v2/securityweek/article` | Read one SecurityWeek story: headline, byline, timestamps, and paragraphs. |
| `SecurityweekSearchAsync` | GET / POST `/v2/securityweek/search` | List SecurityWeek stories from the front page or a keyword. |
| `SeekJobAsync` | GET / POST `/v2/seek/job` | Read one SEEK Australia job from its URL or numeric id. |
| `SeekSearchAsync` | GET / POST `/v2/seek/search` | Search SEEK Australia jobs by keyword or by a results URL. |
| `SeekingalphaArticleAsync` | GET / POST `/v2/seekingalpha/article` | Read one Seeking Alpha story: headline, byline, timestamps, and paragraphs. |
| `SeekingalphaSearchAsync` | GET / POST `/v2/seekingalpha/search` | List Seeking Alpha stories from the front page or a keyword. |
| `SelogerAgencyAsync` | GET / POST `/v2/seloger/agency` | Retrieve detailed profile information for a SeLoger real estate agency including contact details, ratings, reviews, and address. |
| `SelogerAgencyRentAsync` | GET / POST `/v2/seloger/agency/rent` | Retrieve paginated rental listings published by a SeLoger agency from its agency ID, profile URL or legacy numeric ID. |
| `SelogerAgencySaleAsync` | GET / POST `/v2/seloger/agency/sale` | Retrieve paginated for-sale listings published by a SeLoger agency from its agency ID, profile URL or legacy numeric ID. |
| `SelogerPropertyAsync` | GET / POST `/v2/seloger/property` | Efficiently extract detailed data from a SeLoger real estate listing including agency info, pricing, photos, description, and property crit… |
| `SelogerSearchAsync` | GET / POST `/v2/seloger/search` | Efficiently extract real estate listings from SeLoger search pages for market insights, property management, and investment analysis. |
| `SephoraProductAsync` | GET / POST `/v2/sephora/product` | Read one European Sephora product by id or product URL. Set region when you are not on the French shop. |
| `SephoraSearchAsync` | GET / POST `/v2/sephora/search` | Search a European Sephora shop by keyword. Region defaults to France. Page through makeup and skincare cards. The US site is a different pa… |
| `SheinProductAsync` | GET / POST `/v2/shein/product` | Retrieve one SHEIN product, including price, images, sizes, and recent reviews. |
| `SheinSearchAsync` | GET / POST `/v2/shein/search` | List SHEIN products for a keyword or a search URL. |
| `ShophouzzProductAsync` | GET / POST `/v2/shophouzz/product` | Retrieve full product details from Shophouzz, including title, price, variants, images, vendor, and structured metadata. |
| `ShopifyAppsAsync` | GET / POST `/v2/shopify/apps` | Retrieve structured details about any Shopify App Store listing, including title, logo, screenshots, pricing plans, categories, and descrip… |
| `ShopifyCatalogAsync` | GET / POST `/v2/shopify/catalog` | List products from a Shopify shop. query is the shop domain or a URL on that shop. page and limit choose the slice. |
| `ShopifyCollectionsAsync` | GET / POST `/v2/shopify/collections` | List collections from a Shopify shop. query is the shop domain or a URL on that shop. page and limit choose the slice. |
| `ShopifyProductAsync` | GET / POST `/v2/shopify/product` | Extract full product details from any Shopify store product page, including title, variants, pricing, images, inventory, and options. |
| `SiArticleAsync` | GET / POST `/v2/si/article` | Read one Sports Illustrated story: headline, byline, timestamps, and paragraphs. |
| `SiSearchAsync` | GET / POST `/v2/si/search` | List Sports Illustrated stories from the front page or a keyword. |
| `SimilarwebDomainAsync` | GET / POST `/v2/similarweb/domain` | Retrieve website traffic and engagement metrics for a domain from the public Similarweb page, including visits, bounce rate, rank, keywords… |
| `SimilarwebSearchAsync` | GET / POST `/v2/similarweb/search` | Search the public Similarweb page for websites, companies, and mobile apps related to a keyword. |
| `SkruvatProductAsync` | GET / POST `/v2/skruvat/product` | One Skruvat product. query is the product URL, or a path when region is se, no, dk, or fi. The object is flat and uses the same fields as a… |
| `SkruvatSearchAsync` | GET / POST `/v2/skruvat/search` | Car parts search on Skruvat. query is a keyword such as oljefilter, or a search URL. region is se, no, dk, or fi. page starts at 1. Prices… |
| `SlateArticleAsync` | GET / POST `/v2/slate/article` | Read one Slate story: headline, byline, timestamps, and paragraphs. |
| `SlateSearchAsync` | GET / POST `/v2/slate/search` | List Slate stories from the front page or a keyword. |
| `SmhArticleAsync` | GET / POST `/v2/smh/article` | Read one Sydney Morning Herald story: headline, byline, timestamps, and paragraphs. |
| `SmhSearchAsync` | GET / POST `/v2/smh/search` | List Sydney Morning Herald stories from the front page, a section URL, or a keyword. |
| `SnapedaProductAsync` | GET / POST `/v2/snapeda/product` | SnapEDA Product API: fetch full part page data from a SnapEDA URL or MPN/manufacturer slug. Returns CAD models, datasheet, RoHS, distributo… |
| `SnapedaSearchAsync` | GET / POST `/v2/snapeda/search` | SnapEDA Search API: search electronic parts by keyword or URL on SnapMagic Search (ex-SnapEDA). Returns MPN, manufacturer, pricing, CAD ava… |
| `SpiegelArticleAsync` | GET / POST `/v2/spiegel/article` | Read one Der Spiegel story: headline, byline, timestamps, and paragraphs. |
| `SpiegelSearchAsync` | GET / POST `/v2/spiegel/search` | List Der Spiegel stories from the front page, a section URL, or a keyword. |
| `StadiumgoodsProductAsync` | GET / POST `/v2/stadiumgoods/product` | Read a Stadium Goods product by handle or URL. |
| `StarbucksMenuAsync` | GET / POST `/v2/starbucks/menu` | Full Starbucks menu for one café, with the default-size price of each item. Prices use browser rendering. |
| `StarbucksProductAsync` | GET / POST `/v2/starbucks/product` | One Starbucks item at one café, with a price for every size. Get the café from Search first. Prices use browser rendering. |
| `StarbucksSearchAsync` | GET / POST `/v2/starbucks/search` | Nearest Starbucks cafés from coordinates or a store-locator URL. Returns address, hours, amenities, and the store number used by Menu and P… |
| `StatnewsArticleAsync` | GET / POST `/v2/statnews/article` | Read one STAT News story: headline, byline, timestamps, and paragraphs. |
| `StatnewsSearchAsync` | GET / POST `/v2/statnews/search` | List STAT News stories from the front page, a section URL, or a keyword. |
| `StatsAsync` | GET `/v2/stats` | Infrastructure health for an engine or endpoint over the last hour. Not scoped to your account or tenant. Enabled per account: HTTP 403 mea… |
| `SteamProductAsync` | GET / POST `/v2/steam/product` | Read a Steam app, including the base price and the other editions. |
| `SteamSearchAsync` | GET / POST `/v2/steam/search` | Search the Steam store and return priced game cards. |
| `StockxProductAsync` | GET / POST `/v2/stockx/product` | Retrieve detailed product information from StockX, including market prices, bid/ask data, size variants, and product metadata. |
| `StockxSearchAsync` | GET / POST `/v2/stockx/search` | Search StockX for products by name, brand, SKU, or slug and receive a list of matching items with product IDs, slugs, images, and colorways. |
| `StockxTrendsAsync` | GET / POST `/v2/stockx/trends` | Retrieve trending products on StockX by category, with options to sort by featured, most active, or release date. |
| `StraitstimesArticleAsync` | GET / POST `/v2/straitstimes/article` | Read one The Straits Times story: headline, byline, timestamps, and paragraphs. |
| `StraitstimesSearchAsync` | GET / POST `/v2/straitstimes/search` | List The Straits Times stories from the front page, a section URL, or a keyword. |
| `StubhubEventAsync` | GET / POST `/v2/stubhub/event` | Read one StubHub event from its URL or numeric id, including the lowest printed ticket price. |
| `StubhubSearchAsync` | GET / POST `/v2/stubhub/search` | Search StubHub events by keyword or by a StubHub search URL. The response is the first embedded page. |
| `SubitoAdAsync` | GET / POST `/v2/subito/ad` | Read one Subito ad from its URL, including price, place, and the published timestamp. |
| `SubitoSearchAsync` | GET / POST `/v2/subito/search` | List Subito classifieds for a keyword or a search URL, with price, place, and the published date. |
| `SupplychaindiveArticleAsync` | GET / POST `/v2/supplychaindive/article` | Read one Supply Chain Dive story: headline, byline, timestamps, and paragraphs. |
| `SupplychaindiveSearchAsync` | GET / POST `/v2/supplychaindive/search` | List Supply Chain Dive stories from the front page or a keyword. |
| `TaaftSearchAsync` | GET / POST `/v2/taaft/search` | Search There's An AI For That for AI tools on a task. |
| `TaaftToolAsync` | GET / POST `/v2/taaft/tool` | Read one AI tool from There's An AI For That. |
| `TargetProductAsync` | GET / POST `/v2/target/product` | Get a Target.com product page: price, description, images and variations via browser rendering. |
| `TargetSearchAsync` | GET / POST `/v2/target/search` | Search Target.com by keyword or search URL. Returns product cards with price, rating and pagination via browser rendering. |
| `TdlrLicenseAsync` | GET / POST `/v2/tdlr/license` | Fetch one TDLR license by detail id or SearchResultDetail URL, including status, subtype, DBA, and notes. |
| `TdlrSearchAsync` | GET / POST `/v2/tdlr/search` | Search Texas TDLR licenses by name, city, county, or ZIP. license_type such as AIRREF is required for a useful search. 25 rows per page. |
| `TechcrunchArticleAsync` | GET / POST `/v2/techcrunch/article` | Read one TechCrunch story: headline, byline, timestamps, and paragraphs. |
| `TechcrunchSearchAsync` | GET / POST `/v2/techcrunch/search` | List TechCrunch stories from the front page, a section URL, or a keyword. |
| `TedNoticeAsync` | GET / POST `/v2/ted/notice` | TED notice profile: buyer, lots, deadline, value and documents (100 credits). |
| `TedSearchAsync` | GET / POST `/v2/ted/search` | Search TED procurement notices by keyword or filters. Returns notice cards and pagination (100 credits). |
| `ThaliaProductAsync` | GET / POST `/v2/thalia/product` | Read one Thalia product from its URL. You get price, author or brand, and the product details. |
| `ThaliaSearchAsync` | GET / POST `/v2/thalia/search` | Search Thalia by keyword and page books, media, and gifts. Cards include title, price, and the product link. |
| `ThansenProductAsync` | GET / POST `/v2/thansen/product` | One car part from thansen.dk. query is the full product URL. Prices stay in Danish kroner. |
| `ThansenSearchAsync` | GET / POST `/v2/thansen/search` | Car parts and accessories on thansen.dk. query is a parts keyword such as oliefilter, or a full search URL. page starts at 1. |
| `TheconversationArticleAsync` | GET / POST `/v2/theconversation/article` | Read one The Conversation story: headline, byline, timestamps, and paragraphs. |
| `TheconversationSearchAsync` | GET / POST `/v2/theconversation/search` | List The Conversation stories from the front page, a section URL, or a keyword. |
| `ThediplomatArticleAsync` | GET / POST `/v2/thediplomat/article` | Read one The Diplomat story: headline, byline, timestamps, and paragraphs. |
| `ThediplomatSearchAsync` | GET / POST `/v2/thediplomat/search` | List The Diplomat stories from the front page or a keyword. |
| `TheforkRestaurantAsync` | GET / POST `/v2/thefork/restaurant` | Extract a full TheFork restaurant profile from a restaurant page URL, including ratings, tags, photo gallery, opening hours, and AI review… |
| `TheforkSearchAsync` | GET / POST `/v2/thefork/search` | Search TheFork restaurants from a full search or city URL and retrieve ratings, cuisine, prices, availability, review summaries, and pagina… |
| `TheguardianArticleAsync` | GET / POST `/v2/theguardian/article` | Read one The Guardian story: headline, byline, timestamps, and paragraphs. |
| `TheguardianSearchAsync` | GET / POST `/v2/theguardian/search` | List The Guardian stories from the front page, a section URL, or a keyword. |
| `ThehackernewsArticleAsync` | GET / POST `/v2/thehackernews/article` | Read one The Hacker News story: headline, byline, timestamps, and paragraphs. |
| `ThehackernewsSearchAsync` | GET / POST `/v2/thehackernews/search` | List The Hacker News stories from the front page or a keyword. |
| `ThehillArticleAsync` | GET / POST `/v2/thehill/article` | Read one The Hill story: headline, byline, timestamps, and paragraphs. |
| `ThehillSearchAsync` | GET / POST `/v2/thehill/search` | List The Hill stories from the front page or a keyword. |
| `ThehinduArticleAsync` | GET / POST `/v2/thehindu/article` | Read one The Hindu story: headline, byline, timestamps, and paragraphs. |
| `ThehinduSearchAsync` | GET / POST `/v2/thehindu/search` | List The Hindu stories from the front page, a section URL, or a keyword. |
| `TheinterceptArticleAsync` | GET / POST `/v2/theintercept/article` | Read one The Intercept story: headline, byline, timestamps, and paragraphs. |
| `TheinterceptSearchAsync` | GET / POST `/v2/theintercept/search` | List The Intercept stories from the front page or a keyword. |
| `TherealdealArticleAsync` | GET / POST `/v2/therealdeal/article` | Read one The Real Deal story: headline, byline, timestamps, and paragraphs. |
| `TherealdealSearchAsync` | GET / POST `/v2/therealdeal/search` | List The Real Deal stories from the front page or a keyword. |
| `TherecordArticleAsync` | GET / POST `/v2/therecord/article` | Read one The Record story: headline, byline, timestamps, and paragraphs. |
| `TherecordSearchAsync` | GET / POST `/v2/therecord/search` | List The Record stories from the front page or a keyword. |
| `ThevergeArticleAsync` | GET / POST `/v2/theverge/article` | Read one The Verge story: headline, byline, timestamps, and paragraphs. |
| `ThevergeSearchAsync` | GET / POST `/v2/theverge/search` | List The Verge stories from the front page, a section URL, or a keyword. |
| `ThomasnetCompanyAsync` | GET / POST `/v2/thomasnet/company` | Get a full Thomasnet supplier profile from a company URL, including contact details, product categories, and business information. |
| `ThomasnetSearchAsync` | GET / POST `/v2/thomasnet/search` | Search Thomasnet suppliers from a search or category URL and get company listings, filters, name suggestions, and pagination. |
| `TicketmasterEventAsync` | GET / POST `/v2/ticketmaster/event` | Fetch one Ticketmaster event from a slugged event URL. The slug is searched and the matching event id is returned with the venue address. |
| `TicketmasterSearchAsync` | GET / POST `/v2/ticketmaster/search` | Search Ticketmaster events by keyword. Returns event cards, including Ticketweb partner rows, and pagination. |
| `TiktokPostInfoAsync` | GET / POST `/v2/tiktok/post/info` | One TikTok video. query is the full video URL, /@handle/video/{id}. A profile URL belongs on /v2/tiktok/user/info. The response includes th… |
| `TiktokUserInfoAsync` | GET / POST `/v2/tiktok/user/info` | One TikTok profile. query is a handle, @handle, or the profile URL. A video URL belongs on /v2/tiktok/post/info. A hyphen is not a handle.… |
| `TiktoktopadsAdAsync` | GET / POST `/v2/tiktoktopads/ad` | Get one TikTok Creative Center Top Ad by URL or id: creative, landing page, CTR, and engagement (100 credits). |
| `TiktoktopadsSearchAsync` | GET / POST `/v2/tiktoktopads/search` | Search TikTok Creative Center Top Ads by region, objective, period, and keyword. Returns ad cards and pagination (100 credits). |
| `TimeArticleAsync` | GET / POST `/v2/time/article` | Read one Time story: headline, byline, timestamps, and paragraphs. |
| `TimeSearchAsync` | GET / POST `/v2/time/search` | List Time stories from the front page or a keyword. |
| `TimesofindiaArticleAsync` | GET / POST `/v2/timesofindia/article` | Read one The Times of India story: headline, byline, timestamps, and paragraphs. |
| `TimesofindiaSearchAsync` | GET / POST `/v2/timesofindia/search` | List The Times of India stories from the front page, a section URL, or a keyword. |
| `TinylaunchProductAsync` | GET / POST `/v2/tinylaunch/product` | Fetch one TinyLaunch launch, including description, maker, website, screenshots, and comments. |
| `TinylaunchSearchAsync` | GET / POST `/v2/tinylaunch/search` | List TinyLaunch launches for the current period, a past week, or a keyword. |
| `ToriAdAsync` | GET / POST `/v2/tori/ad` | One Tori classified. query is the full ad URL from a search result. |
| `ToriSearchAsync` | GET / POST `/v2/tori/search` | Tori classifieds search. query is a keyword such as pyora, or a results URL. page starts at 1. Tori, the Finnish general for-sale marketpla… |
| `TradeaplaneListingAsync` | GET / POST `/v2/tradeaplane/listing` | Read one Trade-A-Plane aircraft listing from its URL. You get the asking price, the airframe details, and the seller. |
| `TradeaplaneSearchAsync` | GET / POST `/v2/tradeaplane/search` | Search Trade-A-Plane aircraft listings by keyword and page the results. Cards include title, price, and the listing link. |
| `TraderaAdAsync` | GET / POST `/v2/tradera/ad` | One Tradera ad. query is the full item URL from search. |
| `TraderaSearchAsync` | GET / POST `/v2/tradera/search` | Auctions and buy-now ads on tradera.com. query is a keyword such as lampa, or a full search URL. page starts at 1 and maps to paging. |
| `TrustpilotCompanyInfoAsync` | GET / POST `/v2/trustpilot/company/info` | Retrieve Trustpilot company profile data, including trust score, star rating, categories, contact info, and review response behavior. |
| `TuttiAdAsync` | GET / POST `/v2/tutti/ad` | Read one Tutti ad, including price, location, and the published timestamp. |
| `TuttiSearchAsync` | GET / POST `/v2/tutti/search` | List Tutti classifieds from a search URL, with price, location, and the published timestamp. |
| `TweedehandsAdAsync` | GET / POST `/v2/tweedehands/ad` | Read one 2dehands ad, including its price, location, date, description, images, and seller. |
| `TweedehandsSearchAsync` | GET / POST `/v2/tweedehands/search` | List 2dehands classifieds for a keyword or a search URL, with price, location, and the date the card shows. |
| `UneedAlternativesAsync` | GET / POST `/v2/uneed/alternatives` | List the alternatives written up on an Uneed alternatives page. |
| `UneedProductAsync` | GET / POST `/v2/uneed/product` | Retrieve one Uneed product, including its description, maker, images, and similar products. |
| `UneedSearchAsync` | GET / POST `/v2/uneed/search` | List Uneed products from the daily homepage or from a keyword. |
| `UniqloProductAsync` | GET / POST `/v2/uniqlo/product` | Read a Uniqlo product for the UK or France. |
| `UntappdBeerAsync` | GET / POST `/v2/untappd/beer` | Read one Untappd beer, including ABV, IBU, and brewery. |
| `UntappdSearchAsync` | GET / POST `/v2/untappd/search` | Search Untappd beers by keyword. Cards include brewery, ABV, and IBU. next is null when Untappd does not expose a next page. |
| `UpworkFreelancerAsync` | GET / POST `/v2/upwork/freelancer` | Upwork Freelancer API: fetch public freelancer profile data from a profile ID, username or URL. Returns bio, hourly rate, skills, ratings a… |
| `UpworkJobsAsync` | GET / POST `/v2/upwork/jobs` | Upwork Jobs API: search freelance job listings by skill slug or URL. Returns budgets, skills, experience level and pagination via browser r… |
| `UpworkServicesAsync` | GET / POST `/v2/upwork/services` | Upwork Services API: browse Project Catalog listings by category slug or URL. Returns prices, product IDs and pagination via browser render… |
| `UpworkServicesInfoAsync` | GET / POST `/v2/upwork/services/info` | Upwork Services Info API: fetch Project Catalog product details from a product URL. Returns packages, pricing, seller, media and breadcrumb… |
| `UsageAsync` | GET `/v2/usage` | Retrieve real-time usage statistics and credit balance for your Piloterr account. |
| `UsaspendingAwardAsync` | GET / POST `/v2/usaspending/award` | Fetch one US federal award by its generated id or by a usaspending.gov award URL. Amounts are a number plus a display string. |
| `UsaspendingSearchAsync` | GET / POST `/v2/usaspending/search` | Search US federal awards by keyword. award_type selects one group: contract (default), grant, idv, or loan. Amounts are a number plus a dis… |
| `UsatodayArticleAsync` | GET / POST `/v2/usatoday/article` | Read one USA Today story: headline, byline, timestamps, and paragraphs. |
| `UsatodaySearchAsync` | GET / POST `/v2/usatoday/search` | List USA Today stories from the front page, a section URL, or a keyword. |
| `UtilitydiveArticleAsync` | GET / POST `/v2/utilitydive/article` | Read one Utility Dive story: headline, byline, timestamps, and paragraphs. |
| `UtilitydiveSearchAsync` | GET / POST `/v2/utilitydive/search` | List Utility Dive stories from the front page or a keyword. |
| `V20minutesArticleAsync` | GET / POST `/v2/20minutes/article` | Read one 20 Minutes story: headline, byline, timestamps, and paragraphs. |
| `V20minutesSearchAsync` | GET / POST `/v2/20minutes/search` | List 20 Minutes stories from the front page, a section URL, or a keyword. |
| `VarietyArticleAsync` | GET / POST `/v2/variety/article` | Read one Variety story: headline, byline, timestamps, and paragraphs. |
| `VarietySearchAsync` | GET / POST `/v2/variety/search` | List Variety stories from the front page or a keyword. |
| `VerkkokauppaProductAsync` | GET / POST `/v2/verkkokauppa/product` | One product on verkkokauppa.com. query is the full product URL. Prices stay in EUR. Sony WH-1000XM6 is 339 EUR, displayed 339,00, brand Son… |
| `VerkkokauppaSearchAsync` | GET / POST `/v2/verkkokauppa/search` | Search verkkokauppa.com. query is a keyword such as sony, or a full search URL. Prices stay in EUR. |
| `VestiairecollectiveProductAsync` | GET / POST `/v2/vestiairecollective/product` | Fetch one Vestiaire Collective listing by product URL. The response is a flat object with price, size, condition, and seller. |
| `VestiairecollectiveSearchAsync` | GET / POST `/v2/vestiairecollective/search` | Search Vestiaire Collective by keyword or catalog URL. Each card has brand, name, price, size, and a product link. |
| `Vg247ArticleAsync` | GET / POST `/v2/vg247/article` | Read one VG247 story: headline, byline, timestamps, and paragraphs. |
| `Vg247SearchAsync` | GET / POST `/v2/vg247/search` | List VG247 stories from the front page or a keyword. |
| `VikingcruisesSearchAsync` | GET / POST `/v2/vikingcruises/search` | Search Viking ocean cruise itineraries by region or from a search URL. Each itinerary includes the route, the departure range, and the star… |
| `VintedItemAsync` | GET / POST `/v2/vinted/item` | Fetch a Vinted listing by item URL or numeric ID. Parses the public item page (Next.js payload), returns a normalized snake_case object wit… |
| `VintedSearchAsync` | GET / POST `/v2/vinted/search` | Search Vinted second-hand listings by keyword or catalog URL across vinted.fr, vinted.com and other domains. Returns results and pagination. |
| `VintedUserInfoAsync` | GET / POST `/v2/vinted/user/info` | Retrieve public Vinted seller profile by member URL or user ID. Returns the raw /api/v2/users/{id} object: login, photo, feedback stats, fo… |
| `VirginvoyagesSailingAsync` | GET / POST `/v2/virginvoyages/sailing` | Fetch one Virgin Voyages itinerary. Returns the from-price, the ships, and every departure on that itinerary. Pass currency as USD, GBP, AU… |
| `VirginvoyagesSearchAsync` | GET / POST `/v2/virginvoyages/search` | Search Virgin Voyages departures on the voyage planner. Each page returns 20 sailings, with the ship, dates, departure port, and the per-sa… |
| `VivanunciosAdAsync` | GET / POST `/v2/vivanuncios/ad` | Read one Vivanuncios listing from its URL. Returns the price, the covered area, the address and the full listing text. |
| `VivanunciosSearchAsync` | GET / POST `/v2/vivanuncios/search` | Search Vivanuncios listings by place or results URL. Returns price, location, area and pagination. |
| `VivarealPropertyAsync` | GET / POST `/v2/vivareal/property` | Read one Viva Real property from its URL. The price follows the operation of that URL, so a sale link stays a sale price. |
| `VivarealSearchAsync` | GET / POST `/v2/vivareal/search` | Search Viva Real by city and operation, sale or rent. Page with pagina. Development cards and 'from' prices are left out. |
| `VoxArticleAsync` | GET / POST `/v2/vox/article` | Read one Vox story: headline, byline, timestamps, and paragraphs. |
| `VoxSearchAsync` | GET / POST `/v2/vox/search` | List Vox stories from the front page or a keyword. |
| `WallapopAdAsync` | GET / POST `/v2/wallapop/ad` | Read one Wallapop ad from its URL, including price, city, and the modification time the page publishes. |
| `WallapopSearchAsync` | GET / POST `/v2/wallapop/search` | List Wallapop classifieds for a keyword or a search URL, with the title, link, and price shown on each card. |
| `WalmartProductAsync` | GET / POST `/v2/walmart/product` | Walmart product by URL or item id. Returns price, specifications, images, fulfillment options, seller offers, and a review summary. |
| `WalmartReviewsAsync` | GET / POST `/v2/walmart/reviews` | Walmart reviews by item id or URL. Returns the star breakdown, highlighted reviews, mentions, and one page of customer reviews. |
| `WalmartSearchAsync` | GET / POST `/v2/walmart/search` | Search Walmart by keyword or search URL. Returns product cards with offer price, unit price, rating, seller, shipping flags, and pagination. |
| `WalmartSellerAsync` | GET / POST `/v2/walmart/seller` | Walmart seller by catalog id or URL. Returns the seller profile and one page of that seller's products. |
| `WalmartSuggestAsync` | GET / POST `/v2/walmart/suggest` | Get Walmart.com search autocomplete suggestions for a keyword via browser rendering, with optional US ZIP code localization. |
| `WarontherocksArticleAsync` | GET / POST `/v2/warontherocks/article` | Read one War on the Rocks story: headline, byline, timestamps, and paragraphs. |
| `WarontherocksSearchAsync` | GET / POST `/v2/warontherocks/search` | List War on the Rocks stories from the front page or a keyword. |
| `WashingtonpostArticleAsync` | GET / POST `/v2/washingtonpost/article` | Read one The Washington Post story: headline, byline, timestamps, and paragraphs. |
| `WashingtonpostSearchAsync` | GET / POST `/v2/washingtonpost/search` | List The Washington Post stories from the front page, a section URL, or a keyword. |
| `WebsiteAntibotAsync` | GET `/v2/website/antibot` | Detect which anti-bot protection protects a website before you scrape. Get the vendor, confidence level, and matching clues from a single U… |
| `WebsiteCrawlerAsync` | GET / POST `/v2/website/crawler` | Fetch public pages with fast HTTP crawling (no JavaScript). Best first choice for static or server-rendered HTML; use Rendering or WebUnloc… |
| `WebsiteEmailPhoneExtractorAsync` | GET / POST `/v2/website/email_phone_extractor` | Extract emails and phone numbers from websites for comprehensive contact details, including social media profiles across 12+ platforms. |
| `WebsiteRenderingAsync` | GET / POST `/v2/website/rendering` | Render JavaScript-heavy pages in a headless browser and return post-render HTML. Use when Crawler returns empty DOM; escalate to WebUnlocke… |
| `WebsiteScreenshotAsync` | GET / POST `/v2/website/screenshot` | Browser-like Screenshot API that captures webpages as PNG/JPEG/WebP or PDF for previews, QA, reporting, monitoring, and archiving no headle… |
| `WebsiteTechnologyAsync` | GET / POST `/v2/website/technology` | Identify the technologies behind any website CMS, frameworks, analytics, CDN, hosting, and more, for competitive market analysis and techno… |
| `WebsiteWebunlockerAsync` | GET / POST `/v2/website/webunlocker` | Bypass advanced anti-bot systems (Cloudflare, DataDome, Akamai, PerimeterX) on whitelisted domains. Combines browser rendering and unlock t… |
| `WeiboPostInfoAsync` | GET / POST `/v2/weibo/post/info` | Retrieve one public Weibo post by post id, including text, images, publish time, engagement counts, and author profile. |
| `WeiboSearchAsync` | GET / POST `/v2/weibo/search` | Search public Weibo posts by keywords. Each post includes the author, text, publish time, engagement counts, image, and video link. |
| `WelcometothejungleCompanyAsync` | GET / POST `/v2/welcometothejungle/company` | Welcome to the Jungle company profile: headcount, offices, sectors and website (100 credits). |
| `WelcometothejungleSearchAsync` | GET / POST `/v2/welcometothejungle/search` | Search Welcome to the Jungle jobs. Returns offer cards and pagination (100 credits). |
| `WellfoundCompanyInfoAsync` | GET / POST `/v2/wellfound/company/info` | Retrieve startup and company data from Wellfound (formerly AngelList), including description, funding, team size, hiring status, and social… |
| `WhatnotProductAsync` | GET / POST `/v2/whatnot/product` | Get one Whatnot listing, including price, seller, and the created date when the page prints one. |
| `WhatnotSearchAsync` | GET / POST `/v2/whatnot/search` | List Whatnot live shows and product listings for a keyword. |
| `WillhabenAdAsync` | GET / POST `/v2/willhaben/ad` | Read one willhaben ad, including its price, location, published date, description, images, and seller. |
| `WillhabenSearchAsync` | GET / POST `/v2/willhaben/search` | List willhaben classifieds for a keyword or a search URL, with price, location, and the date the card publishes. |
| `WortenProductAsync` | GET / POST `/v2/worten/product` | Read one Worten Portugal product from its URL. Returns the brand, the stock, the GTIN, and the printed discount. |
| `WortenSearchAsync` | GET / POST `/v2/worten/search` | Search Worten Portugal by keyword or search URL. Returns the current price, the struck price, and the printed discount. |
| `XPostInfoAsync` | GET / POST `/v2/x/post/info` | X Post Info API: fetch public tweet data (text, likes, retweets, views, media) from a status URL or tweet ID via browser rendering. |
| `XProfileInfoAsync` | GET / POST `/v2/x/profile/info` | X Profile Info API: fetch public X/Twitter profile data (bio, followers, verification, avatars) from a username or URL via browser renderin… |
| `YahooSearchAsync` | GET / POST `/v2/yahoo/search` | Query Yahoo via API and retrieve structured organic results with country and language. |
| `YahoofinanceArticleAsync` | GET / POST `/v2/yahoofinance/article` | Read one Yahoo Finance story: headline, byline, timestamps, and paragraphs. |
| `YahoofinanceSearchAsync` | GET / POST `/v2/yahoofinance/search` | List Yahoo Finance stories from the front page or a keyword. |
| `YahoosportsArticleAsync` | GET / POST `/v2/yahoosports/article` | Read one Yahoo Sports story: headline, byline, timestamps, and paragraphs. |
| `YahoosportsSearchAsync` | GET / POST `/v2/yahoosports/search` | List Yahoo Sports stories from the front page or a keyword. |
| `YellowpagesBusinessAsync` | GET / POST `/v2/yellowpages/business` | Extract a full Yellow Pages business profile from a listing URL, including phone, website, categories, and ratings via browser rendering. |
| `YellowpagesSearchAsync` | GET / POST `/v2/yellowpages/search` | Search Yellow Pages businesses from a full search URL and retrieve names, phones, addresses, ratings, opening hours, and pagination via bro… |
| `YelpBusinessAsync` | GET / POST `/v2/yelp/business` | Fetch a Yelp business profile from a full business URL with phone, address, website, logo, hours, and claim status. |
| `YelpReviewsAsync` | GET / POST `/v2/yelp/reviews` | Fetch paginated Yelp reviews for a business with rating, text, author profile, reactions, and attached photos or videos. |
| `YelpSearchAsync` | GET / POST `/v2/yelp/search` | Search Yelp by keyword and location and retrieve paginated business cards with ratings, categories, photos, and sponsored flags. |
| `ZalandoProductAsync` | GET / POST `/v2/zalando/product` | Read a Zalando product page. The shop and the currency follow the URL host. |
| `ZalandoSearchAsync` | GET / POST `/v2/zalando/search` | Search a Zalando country shop. region is the host suffix (at, be, bg, ch, co.uk, cz, de, dk, ee, es, fi, fr, gr, hr, hu, ie, it, lt, lu, lv… |
| `ZapimoveisAdAsync` | GET / POST `/v2/zapimoveis/ad` | Get a full Zap Imóveis listing by URL: price, IPTU, features, coordinates, images, and publisher (100 credits). |
| `ZapimoveisSearchAsync` | GET / POST `/v2/zapimoveis/search` | Search Zap Imóveis listings by city or search URL. Returns prices, IPTU, condominium fees, rooms, and pagination (100 credits). |
| `ZazzleProductAsync` | GET / POST `/v2/zazzle/product` | Fetch one Zazzle product by its product URL or by a slug that ends in the numeric product id. |
| `ZazzleSearchAsync` | GET / POST `/v2/zazzle/search` | Search Zazzle products by keyword. page maps to the pg parameter. Prices are a number plus a display string. |
| `ZillowPropertyAsync` | GET / POST `/v2/zillow/property` | Extract full property details from a Zillow homedetails URL, including specs, photos, schools, tax history, and agent attribution. |
| `ZillowSearchAsync` | GET / POST `/v2/zillow/search` | Search Zillow listings from a search or map URL and retrieve prices, beds, baths, coordinates, and listing status. |
| `ZonapropPropertyAsync` | GET / POST `/v2/zonaprop/property` | Read one ZonaProp listing from its URL. You get the asking price in USD or ARS, the address, and the publisher. |
| `ZonapropSearchAsync` | GET / POST `/v2/zonaprop/search` | Search ZonaProp for apartments or houses in an Argentine city. Page with pagina. A few featured ads can repeat. Development projects priced… |
| `ZooplaPropertyAsync` | GET / POST `/v2/zoopla/property` | Extract full property details from a Zoopla listing URL, including price, specs, photo gallery, EPC rating, coordinates, and agent data. |
| `ZooplaSearchAsync` | GET / POST `/v2/zoopla/search` | Search Zoopla listings from a search URL and retrieve prices, specs, photos, agency info, and pagination. |
| `ZooplusProductAsync` | GET / POST `/v2/zooplus/product` | Read one Zooplus product by id or URL, in the region of that shop. Variants keep their own price and EAN. |
| `ZooplusSearchAsync` | GET / POST `/v2/zooplus/search` | Search a Zooplus country shop by keyword. Region defaults to France. Page through food, litter, and accessory cards with local prices. |
| `ZoroProductAsync` | GET / POST `/v2/zoro/product` | Get a Zoro product page: title, brand, USD price, Zoro number, manufacturer number, images, and specifications. |
| `ZoroSearchAsync` | GET / POST `/v2/zoro/search` | Search Zoro by keyword or category URL. Returns product cards with USD price, brand, Zoro number, and pagination. |

## All Piloterr SDKs

| SDK | Package | Install |
| --- | --- | --- |
| Node.js | [`@piloterr/sdk`](https://www.npmjs.com/package/@piloterr/sdk) | `npm install @piloterr/sdk` |
| Python | [`piloterr`](https://pypi.org/project/piloterr/) | `pip install piloterr` |
| Go | [`piloterr-go`](https://pkg.go.dev/github.com/piloterr/piloterr-go) | `go get github.com/piloterr/piloterr-go` |
| .NET | [`Piloterr`](https://www.nuget.org/packages/Piloterr) | `dotnet add package Piloterr` |
| Ruby | [`piloterr`](https://rubygems.org/gems/piloterr) | `gem install piloterr` |
| PHP | [`piloterr/sdk`](https://packagist.org/packages/piloterr/sdk) | `composer require piloterr/sdk` |
| Java | [`piloterr-java`](https://github.com/piloterr/piloterr-java) | build from source, see its README |
| CLI | [`@piloterr/cli`](https://www.npmjs.com/package/@piloterr/cli) | `npm install -g @piloterr/cli` |
| MCP server | [`@piloterr/mcp`](https://www.npmjs.com/package/@piloterr/mcp) | `npx -y @piloterr/mcp` |

## License

MIT — see [LICENSE](LICENSE).
