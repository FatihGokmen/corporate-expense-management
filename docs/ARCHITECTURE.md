# Mimari

## Genel görünüm

```
                    ┌──────────────┐
  istemci ─────────▶│   Gateway    │  YARP, tek giriş noktası, birleşik Scalar
                    └──────┬───────┘
              /identity, /connect, /.well-known      /expense
                    │                                   │
             ┌──────▼──────┐                     ┌──────▼──────┐
             │  Identity   │◀── JWKS / token ────│   Expense   │
             │ (Duende IS) │                     │             │
             └──────┬──────┘                     └──┬───────┬──┘
                    │                    outbox     │       │  GET /internal/v1/expenses/{id}
              identity_db              ┌────────────▼┐      │  (client_credentials token)
                                       │  RabbitMQ   │      │
                                       │expense.events│     │
                                       └──────┬──────┘      │
                                              │      ┌──────┴───────┐
                                              └─────▶│ Notification │
                                                     └──────┬───────┘
                                                      notification_db (inbox)
```

| Servis | Sorumluluk | Veritabanı |
|---|---|---|
| Identity | Kiracılar, kullanıcılar, roller; OAuth2 token üretimi | `identity_db` |
| Expense | Harcama talepleri, onay akışı, kur dönüşümü, event yayını | `expense_db` |
| Notification | Event'leri dinler, talebin güncel hâlini Expense'ten okur, bildirimi loglar | `notification_db` (yalnız inbox) |
| Gateway | Yönlendirme, istek boyutu ve IP başına hız sınırı, `/internal` yollarını kapatma | yok |

Her servisin kendi PostgreSQL veritabanı ve yalnız o veritabanına yetkili kendi kullanıcısı var (`deploy/postgres/init`). Servisler birbirinin tablosuna erişmez.

## Katmanlar

Her servis Onion mimariyle dört projeye ayrılır:

```
Api  ──▶  Infrastructure  ──▶  Application  ──▶  Domain
 └──────────────────────────────▶┘
```

- **Domain**: Entity'ler, iş kuralları, domain event'ler. Hiçbir çerçeveye bağımlı değil. Örneğin onay kuralı (`ApprovalPolicy`, 5.000 TL eşiği) ve durum geçişleri `Expense` aggregate'inin içinde.
- **Application**: Kullanım senaryoları (`ExpenseService`, `ExpenseApprovalService`), DTO'lar, FluentValidation doğrulayıcıları, repository ve dış servis arayüzleri.
- **Infrastructure**: EF Core, repository'ler, RabbitMQ, HTTP istemcileri, kur sağlayıcı.
- **Api**: Controller'lar, kimlik doğrulama, OpenAPI.

Ortak altyapı `src/BuildingBlocks` altında aynı katmanlara bölünmüştür. Servisler arası sözleşme (integration event'ler) `src/Contracts/Expense.IntegrationEvents` projesindedir; servisler birbirinin koduna referans vermez.

Bağımlılık yönü `tests/Architecture.Tests` içindeki NetArchTest kurallarıyla korunur: Domain ve Application, EF Core / ASP.NET Core / RabbitMQ'ya referans veremez.

## Çok kiracılılık

- Kiracı bilgisi token'daki `tenant_id` claim'inden gelir. İstemcinin gönderdiği `X-Tenant-Id` header'ı kullanıcı isteklerinde yok sayılır.
- Kiracıya ait tüm entity'lerde EF Core named query filter ile `TenantId` filtresi uygulanır.
- `TenantGuardInterceptor` kayıt sırasında yeni entity'ye kiracıyı yazar, başka kiracıya ait bir kaydın değiştirilmesini engeller.
- Servisten servise çağrılarda (Notification → Expense) kiracı, event'teki `x-tenant-id` header'ından alınır ve yalnız `expense.internal` scope'una sahip servis token'ıyla kabul edilir.

## Kimlik doğrulama

Duende IdentityServer:

- Kullanıcı girişi: resource owner password grant + `tenant` parametresi. `POST /api/v1/auth/login` bunu saran sade bir uç noktadır.
- Refresh token tek kullanımlıktır; çıkışta iptal edilir.
- Giriş uç noktasında IP başına hız sınırı ve hesap kilitleme var.
- Notification servisi `client_credentials` ile `expense.internal` scope'lu token alır (`Duende.AccessTokenManagement`, token önbellekli).
- Expense ve Identity token'ları kendileri doğrular; gateway doğrulama yapmaz.

### Access token şifreleme

Access token önce IdentityServer'ın RSA anahtarıyla imzalanır, sonra şifrelenir (JWE, RFC 7516). İstemci token'ı taşır ama içindeki kullanıcı, kiracı ve rol bilgisini okuyamaz.

- Algoritma: `alg: dir`, `enc: A256CBC-HS512`. Şifreli metin HMAC ile doğrulandığı için üzerinde değişiklik yapılmış token açılmaz.
- Anahtar: Identity ve Expense'in paylaştığı 512 bitlik anahtar, `TokenEncryption:Key` (compose'da `TOKEN_ENCRYPTION_KEY`). Anahtar yoksa ya da boyu yanlışsa servis açılmaz.
- Üretim: `EncryptedTokenCreationService`, Duende'nin imzalı token'ını alıp şifreler. Refresh token zaten içi boş bir referans olduğu için şifrelenmez.
- Doğrulama: Expense'te JwtBearer token'ı açar, ardından imza, issuer, audience ve süreyi her zamanki gibi doğrular. Identity'nin kendi kullanıcı API'sinde `DecryptingTokenValidator` token'ı açıp IdentityServer'ın doğrulayıcısına verir.
- İmzalı ama şifrelenmemiş token iki tarafta da reddedilir.
- Notification'ın aldığı `client_credentials` token'ı da şifrelidir; Notification token'ı açmaz, yalnız Expense'e taşır.

## Onay akışı

```
Draft ──submit──▶ Pending/AwaitingHr ──HR onay──┬─(≤ 5.000 TL)──▶ Approved
  │                     │                      └─(> 5.000 TL)──▶ Pending/AwaitingAdmin ──Admin onay──▶ Approved
  │                     └──HR red──▶ Rejected                         └──Admin red──▶ Rejected
  └── sahibi düzenler / siler (soft delete)
```

- Döviz cinsinden taleplerde TL karşılığı onaya gönderimde hesaplanır ve kur talepte saklanır; sonraki kur değişiklikleri onay seviyesini değiştirmez.
- Kendi talebine karar verilemez; aynı kişi hem İK hem Admin onayını veremez.
- Eşzamanlı iki onay PostgreSQL `xmin` sütunu üzerinden optimistic concurrency ile yakalanır (`409`).

## Event akışı

| Domain event | Integration event | Routing key | Bildirim |
|---|---|---|---|
| `ExpenseSubmittedDomainEvent` | `ExpenseCreated` | `expense.created` | İK rolüne: onay bekleyen talep |
| `ExpenseApprovedDomainEvent` (son onay) | `ExpenseApproved` | `expense.approved` | Talep sahibine |
| `ExpenseRejectedDomainEvent` | `ExpenseRejected` | `expense.rejected` | Talep sahibine |

**Yayın (Outbox).** `DomainEventsToOutboxInterceptor`, aggregate üzerindeki domain event'leri iş verisiyle aynı transaction içinde `outbox_messages` tablosuna yazar. Arka plandaki dispatcher bir partiyi `FOR UPDATE SKIP LOCKED` ile kendine ayırır (`lock_id`, `locked_until`), yayını transaction dışında yapar ve publisher confirm geldikten sonra mesajı gönderildi olarak işaretler. Birden fazla instance aynı mesajı aynı anda almaz; yayın sırasında süreç ölürse kilit süresi dolunca başka instance devralır.

**Tüketim (Inbox).** Notification, `notification.expense-events` kuyruğunu dinler. Her mesaj işlenmeden önce `inbox_messages` tablosuna `INSERT … ON CONFLICT DO NOTHING` ile kaydedilir; aynı mesaj ikinci kez gelirse atlanır. Hata durumunda Polly ile birkaç kez yeniden denenir, olmazsa mesaj `nack` edilip `notification.expense-events.dlq` kuyruğuna düşer. Eski inbox kayıtları arka plan servisiyle temizlenir.

**Event'te ne var?** Event'ler yalnız kimlik ve karar bilgisini taşır (`ExpenseId`, `RequesterId`, red nedeni). Notification bildirimi oluştururken talebin güncel hâlini `GET /internal/v1/expenses/{id}` ile Expense'ten okur. Bu çağrı `AddStandardResilienceHandler` (retry, deneme başına timeout, circuit breaker) arkasındadır.

RabbitMQ topolojisi (`deploy/rabbitmq/definitions.template.json`) açılışta yüklenir: `/expense` vhost'u, `expense.events` topic exchange'i, kuyruklar, DLX ve servis başına en az yetkili kullanıcılar.

## Correlation ID

- İstekteki `X-Correlation-ID` alınır, yoksa üretilir ve yanıtta geri döner.
- Değer `AsyncLocal` tabanlı `CorrelationContext` içinde tutulur; Serilog her log satırına ekler.
- Outbox mesajına yazılır, RabbitMQ'da `x-correlation-id` header'ı ile taşınır.
- Notification, mesajı işlerken aynı değeri kullanır ve Expense'e yaptığı HTTP çağrısına header olarak ekler.

Sonuç: Seq'te tek bir `CorrelationId` ile gateway, Expense, Notification ve geri çağrı aynı akışta görünür.

## Veri erişimi

- Generic `IRepository<T>` (`EfRepository<T>`) ve `IUnitOfWork`; servise özel sorgular kendi repository'sinde (`IExpenseRepository`).
- Interceptor'lar: kiracı koruması, soft delete (silme `IsDeleted = true` olarak güncellenir), audit alanları (`CreatedAt/By`, `UpdatedAt/By`), domain event → outbox.
- Kendi tablosu olan alt kayıtlar (onay geçmişi, kullanıcı rolleri) da `TenantId` taşır ve soft delete edilir; tenant'ı bağlı oldukları kayıttan alırlar. Kaldırılan rol silinmez, işaretlenir. Aynı işlemde geri verilirse aynı kayıt yeniden açılır; daha sonraki bir işlemde verilirse yeni satır açılır, eski satır geçmiş olarak kalır (aktif rol tekilliği filtreli unique index ile korunur).
- Liste sorguları sayfalıdır (`page`, `pageSize` ≤ 100) ve `PagedResult<T>` döner.
- Migration'lar her servisin Infrastructure projesindedir, açılışta uygulanır.

## Hata yönetimi

Tüm servisler RFC 7807 `ProblemDetails` döner:

| Durum | Kod |
|---|---|
| Doğrulama hatası | 400 (alan bazlı hatalar) |
| Kayıt yok ya da görme yetkisi yok | 404 |
| Rol yetkisi yok | 403 |
| İş kuralı ihlali | 409, `code` alanında `expense.self_approval` gibi bir hata kodu |
| Eşzamanlı güncelleme | 409, `code`: `concurrency_conflict` |

## Testler

| Proje | Kapsam |
|---|---|
| `Expense.Tests`, `Identity.Tests`, `Notification.Tests`, `BuildingBlocks.Tests`, `Gateway.Tests` | Birim testleri (xUnit + Moq) |
| `Expense.IntegrationTests`, `Identity.IntegrationTests` | API + gerçek PostgreSQL (Testcontainers) |
| `Architecture.Tests` | Katman bağımlılık kuralları |
| `scripts/smoke-test.*` | Çalışan compose ortamında uçtan uca akış |
