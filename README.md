# Corporate Expense Management

[![CI](https://github.com/FatihGokmen/corporate-expense-management/actions/workflows/ci.yml/badge.svg)](https://github.com/FatihGokmen/corporate-expense-management/actions/workflows/ci.yml)

Çok kiracılı (multi-tenant) kurumsal harcama talep ve onay sistemi. Personel harcama talebi açar, İK ve gerekirse Yönetici onaylar; her adımda ilgili kişilere bildirim gider.

.NET 10, PostgreSQL, RabbitMQ, Duende IdentityServer, YARP, Serilog + Seq. Mimari ayrıntılar için [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md).

## Topoloji

```
                         istemci
                            │ :8080
                    ┌───────▼────────┐
                    │    Gateway     │  YARP, birleşik Scalar, hız sınırı
                    └───┬────────┬───┘
         /identity      │        │      /expense
         /connect       │        │
                ┌───────▼──┐  ┌──▼────────┐
                │ Identity │◀─┤  Expense  │  token doğrulama (JWKS)
                │  :5001   │  │   :5002   │
                └────┬─────┘  └──┬─────▲──┘
                     │           │     │ GET /internal/v1/expenses/{id}
               identity_db   expense_db│ (client_credentials token)
                             + outbox  │
                                 │     │
                    ┌────────────▼──┐  │
                    │   RabbitMQ    │  │
                    │ expense.events│  │
                    └────────┬──────┘  │
                             │   ┌─────┴────────┐
                             └──▶│ Notification │  bildirimi loglar
                                 │    :5003     │
                                 └──────┬───────┘
                                 notification_db (inbox)

  Tüm servisler logları Seq'e (:5341) yazar.
```

| Servis | Görev | Veritabanı |
|---|---|---|
| Gateway | Tek giriş noktası, yönlendirme, `/internal` yollarını dışarıya kapatır | yok |
| Identity | Kiracı, kullanıcı ve rol yönetimi; OAuth2 token (Duende IdentityServer) | `identity_db` |
| Expense | Harcama talepleri, onay akışı, kur dönüşümü, event yayını (outbox) | `expense_db` |
| Notification | Event'leri dinler, talep detayını Expense'ten HTTP ile okur, bildirimi loglar | `notification_db` |

Her servisin kendi PostgreSQL veritabanı ve yalnız o veritabanına yetkili kendi kullanıcısı var; veritabanları aynı PostgreSQL konteynerinde durur.

**Mesajlaşma.** Expense, event'leri `/expense` vhost'undaki `expense.events` topic exchange'ine yayınlar. `notification.expense-events` kuyruğu `expense.*` routing key'iyle bu exchange'e bağlıdır; işlenemeyen mesajlar `expense.events.dlx` üzerinden `notification.expense-events.dlq` kuyruğuna düşer.

| Event | Routing key | Kime bildirim |
|---|---|---|
| `ExpenseCreated` (talep onaya gönderildi) | `expense.created` | İK |
| `ExpenseApproved` (son onay verildi) | `expense.approved` | Talep sahibi |
| `ExpenseRejected` | `expense.rejected` | Talep sahibi |

## Hızlı başlangıç

Gerekenler: Docker (Compose v2). Başka bir şey kurmanıza gerek yok.

```bash
git clone https://github.com/FatihGokmen/corporate-expense-management.git
cd corporate-expense-management
docker compose up -d --build
```

İlk açılışta imajlar derlenir, birkaç dakika sürebilir. Servisler birbirinin sağlık kontrolünü bekleyerek sırayla kalkar; `docker compose ps` çıktısında hepsi `healthy` olduğunda sistem hazırdır.

`.env` dosyası zorunlu değil, tüm değişkenlerin yerel geliştirme için varsayılanı var. Port çakışması varsa `.env.example` dosyasını `.env` olarak kopyalayıp portları değiştirin.

Uçtan uca kontrol (oturum açma → talep → İK onayı → Yönetici onayı → bildirim logu):

```bash
bash scripts/smoke-test.sh          # Linux / macOS / Git Bash
powershell -ExecutionPolicy Bypass -File scripts/smoke-test.ps1   # Windows
```

Temiz başlangıç için (veritabanı init betikleri yalnız boş volume'da çalışır):

```bash
docker compose down -v
```

## Adresler

| Ne | Adres | Not |
|---|---|---|
| API Gateway + Scalar | http://localhost:8080/scalar | Tek giriş noktası, tüm API'ler burada |
| Identity API | http://localhost:5001/scalar | Doğrudan erişim (geliştirme) |
| Expense API | http://localhost:5002/scalar | Doğrudan erişim (geliştirme) |
| Notification | http://localhost:5003/health/ready | Yalnız sağlık kontrolü, HTTP API'si yok |
| Seq (loglar) | http://localhost:5341 | Giriş yok (yalnız yerel geliştirme için) |
| RabbitMQ yönetim | http://localhost:15672 | admin / `admin_dev_password`, vhost `/expense` |

Scalar'da önce `POST /identity/api/v1/auth/login` ile token alın (giriş uç noktası IP başına dakikada 10 istekle sınırlı), sonra sağ üstteki kimlik doğrulama alanına `accessToken` değerini girin. Hazır istekler için [requests/expense-flow.http](requests/expense-flow.http) (VS Code REST Client / Rider / Visual Studio).

## Demo kullanıcılar

İki kiracı var: `acme` (Acme Teknoloji) ve `globex` (Globex Lojistik). Kiracı izolasyonunu göstermek için ikisinde de aynı e-posta adresleri kullanıldı; giriş yaparken `tenantCode` hangi şirkete girdiğinizi belirler. Tüm şifreler `Demo123!`.

| E-posta | Rol |
|---|---|
| admin@demo.com | Admin |
| hr@demo.com | HR |
| ayse@demo.com | Personnel |
| mehmet@demo.com | Personnel |
| yonetici@demo.com | HR + Admin |

```json
POST /identity/api/v1/auth/login
{ "tenantCode": "acme", "email": "ayse@demo.com", "password": "Demo123!" }
```

Her kiracıda örnek harcama kayıtları da seed edilir (taslak, bekleyen, onaylı, reddedilmiş).

## İş kuralları

- Talep `Draft` olarak açılır, sahibi düzenleyip silebilir; onaya gönderilince `Pending` olur.
- Tutar 5.000 TL ve altındaysa yalnız İK onayı yeterlidir. Üzerindeyse önce İK, sonra Admin onaylar.
- Döviz cinsinden taleplerde (USD, EUR) TL karşılığı onaya gönderim anında hesaplanır ve talepte saklanır. Kur servisi mock (`ExchangeRates` ayarı).
- Red nedeni en az 10, açıklama en az 20 karakter olmalıdır.
- Kimse kendi talebini onaylayamaz; İK onayını veren kişi aynı talebi Admin olarak da onaylayamaz.
- Personel yalnız kendi taleplerini görür. İK ve Admin kiracının tüm taleplerini taslaklar dahil görür; taslağı yalnız sahibi düzenleyebilir, silebilir ve onaya gönderebilir.
- Görülmeyen ya da başka kiracıya ait talep için `404` döner, kaydın varlığı açığa çıkmaz.
- Silme soft delete'tir.

## Gereksinimler ve karşılıkları

| Gereksinim | Nerede |
|---|---|
| Multi-tenant, Admin/HR/Personnel rolleri | Token'daki `tenant_id`, EF Core global query filter + kayıt sırasında kiracı koruması (`TenantGuardInterceptor`) |
| En az 2 mikroservis, database per service | Identity, Expense, Notification; her birinin ayrı PostgreSQL veritabanı ve kullanıcısı (`deploy/postgres/init`) |
| RabbitMQ eventleri | `ExpenseCreated`, `ExpenseApproved`, `ExpenseRejected` (`src/Contracts/Expense.IntegrationEvents`) |
| Notification → Expense HTTP + Polly | `ExpenseClient`, standart resilience handler (retry, timeout, circuit breaker), client_credentials token |
| Onion mimari | Her serviste Domain / Application / Infrastructure / Api; bağımlılık yönü mimari testlerle korunuyor |
| Generic Repository + Unit of Work | `BuildingBlocks.Infrastructure/Persistence` |
| Soft delete | `ISoftDeletable` + interceptor + query filter |
| Pagination ve filtreler | `GET /api/v1/expenses?from=&to=&status=&category=&page=&pageSize=` (pageSize en fazla 100) |
| Migration ve seed | EF Core migrations, açılışta uygulanır; demo kiracı, kullanıcı ve harcamalar |
| Outbox (bonus) | Domain event'ler aynı transaction'da outbox tablosuna yazılır, arka plan servisi yayınlar |
| OAuth2 (bonus) | Duende IdentityServer: password grant (+ `tenant`), refresh token, servisler arası client_credentials. Access token imzalı ve şifreli (JWE), ayrıntı [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md#access-token-şifreleme) |
| Unit test (bonus) | xUnit + Moq; entegrasyon testleri Testcontainers ile gerçek PostgreSQL üstünde |
| docker-compose (bonus) | Tek komutla tüm sistem |
| Swagger / Scalar (bonus) | Gateway üstünden birleşik Scalar |
| Correlation ID (bonus) | `X-Correlation-ID` header'ı; HTTP, RabbitMQ mesajı ve loglarda taşınır |

## Varsayımlar

- Kur bilgisi için harici servis yerine ayardan okunan sabit kurlar kullanıldı (şirketin yanıtına göre mock yeterli).
- Bildirimler gerçekten gönderilmez ve saklanmaz, loglanır. Seq'te `Notification sent` mesajlarına bakılabilir.
- Talep onaya gönderildiğinde (`Pending`) İK rolündeki kullanıcılara bildirim gider; onay ve redde talep sahibine.
- Arayüz kapsam dışı, yalnız API.

## Bilinen sınırlar

- 5.000 TL üzeri taleplerde İK onayından sonra Admin'e ayrı bir bildirim gitmez. Dokümandaki üç event'in dışına çıkmamak için yeni bir event eklenmedi; Admin bekleyen talepleri `status=Pending` filtresiyle listeden görür.
- `docker-compose.yml` ve `.env.example` içindeki şifreler ve token şifreleme anahtarı yalnız yerel geliştirme içindir; gerçek ortamda `TOKEN_ENCRYPTION_KEY` yeniden üretilmeli ve gizli tutulmalıdır.
- Access token şifreli olduğu için jwt.io gibi araçlarla içi görüntülenemez. Token içeriğine bakmak gerekirse `TokenEncryption:Key` ile açılır.
- Gateway token doğrulamaz, yalnız yönlendirir; doğrulama her serviste yapılır. `/internal` yolları gateway'den dışarı açılmaz.
- Servisler arası trafik compose ağında düz HTTP'dir; gerçek ortamda TLS arkasında çalışması gerekir.

## Geliştirme

```bash
dotnet build ExpenseManagement.slnx
dotnet test ExpenseManagement.slnx      # entegrasyon testleri için Docker açık olmalı
```

### Servisleri IDE'den çalıştırma

Altyapıyı compose ile, servisleri IDE'den (ya da `dotnet run`) çalıştırmak için:

```bash
docker compose up -d postgres rabbitmq seq
```

Ardından servisleri aşağıdaki sırayla başlatın. Her projede `Development` ortamıyla açılan bir `http` profili var. `appsettings.Development.json` dosyaları compose'daki varsayılan port ve şifrelere göre ayarlı; user-secrets gerekmez.

| Proje | Adres |
|---|---|
| `src/Services/Identity/Identity.Api` | http://localhost:5001 |
| `src/Services/Expense/Expense.Api` | http://localhost:5002 |
| `src/Services/Notification/Notification.Api` | http://localhost:5003 |
| `src/Gateway/Gateway` | http://localhost:8080 |

```bash
dotnet run --project src/Services/Identity/Identity.Api
```

Development ortamında migration'lar açılışta uygulanır, Identity demo verisini yükler.

Notlar:
- Gateway 8080'i kullandığı için compose'daki `gateway` konteyneri aynı anda çalışmamalı.
- `.env` ile altyapı portlarını değiştirdiyseniz servislere de ortam değişkeniyle verin, örneğin `RabbitMq__Port=5673`, `Seq__ServerUrl=http://localhost:5342`.
- Identity, login isteğinde kendi token ucunu `IdentityServer:InternalBaseAddress` üzerinden çağırır. Bu adres Development'ta `http://localhost:5001`, konteynerde `http://localhost:8080`'dir.

## Lisans

MIT
