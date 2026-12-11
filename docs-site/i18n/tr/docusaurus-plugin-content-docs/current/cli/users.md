---
title: "Kullanıcılar: setup-admin, setup-token, reset-password, reset-sign-in-methods, unlock"
description: "Tarayıcı olmadan ilk yöneticiyi oluşturun, yeni bir kurulum token'ı verin, unutulan parolayı veya kaybedilen oturum açma yöntemlerini sıfırlayın ve oturum açma kilidini komut satırından kaldırın."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

Bu komutlar, veri dizinine doğrudan erişerek yerel hesapları yönetir: grafik arayüzü olmayan kurulumlar, betikle yapılan kurulumlar ve
bir yöneticinin hesabının kilitlenmesi gibi durumlar içindir. **Yerel hesaplar** (kullanıcı adı ve parola) için tasarlanmıştır; şirket
SSO sistemiyle oturum açan kullanıcılar kimlik sağlayıcısı tarafından yönetilir.

```text
contextindex setup-admin [user] [--display-name <name>] [--email <address>]
contextindex setup-token [--new]
contextindex reset-password <user>
contextindex reset-sign-in-methods <user>
contextindex unlock <user>
```

`reset-password`, `unlock` ve `reset-sign-in-methods` komutları `users …` komutları olarak da vardır ([komut başvurusu](./reference.mdx#users));
bunlar çalışan bir sunucuyla da kullanılabilir.

Her komut gibi bunlar da veri dizini için `--data <folder>` seçeneğini kabul eder ([CLI başvurusu](./index.md)). Komutları web
sunucusunu çalıştıran hesapla ve bu hesabın veri diziniyle çalıştırın: aksi takdirde başka, belki de boş bir kurulumu değiştirirler.

## Parolalar {#passwords}

`setup-admin` ve `reset-password` komutları, **`CONTEXTINDEX_ADMIN_PASSWORD`** ortam değişkeni ayarlanmışsa parolayı bu değişkenden
alır; aksi takdirde terminalde, girilen karakterleri göstermeden parolayı ister (Backspace çalışır, Enter girişi bitirir).

- İstemler: <span class="ci-msg">Administrator password (min. 12 characters):</span> ve <span class="ci-msg">New password (min. 12
  characters):</span>. Parola **bir kez** istenir; onay istenmez, bu nedenle dikkatli yazın.
- Girdi yönlendirildiğinde (betik, boru hattı, `docker compose exec -T`) istem gösterilmez ve komut şu mesajla durur:
  <span class="ci-msg">error: Set CONTEXTINDEX_ADMIN_PASSWORD when input is redirected.</span>
- Parola kuralları web uygulamasındakiyle aynıdır: en az **4 farklı karakter** içeren en az **12 karakter**; belirli
  karakter sınıfları zorunlu değildir. Uzun bir parola ifadesi uygundur.

:::warning[Parolayı geçmişe ve günlüklere kaydetmeyin]

Komut satırında ayarlanan bir ortam değişkeni kabuk geçmişine kaydedilir. Etkileşimli oturumlarda istemi tercih edin; betiklerde
değeri bir gizli bilgi deposundan okuyun ve ardından ortam değişkenini kaldırın.

:::

## setup-admin {#setup-admin}

Henüz kullanıcısı olmayan bir kurulumun **ilk yöneticisini** oluşturur: [ilk çalıştırma kurulumunun](../getting-started/first-run-setup)
hesap adımında oluşturulanla aynı hesaptır.

| Bağımsız değişken / seçenek | Varsayılan | Etki |
|---|---|---|
| `user` | `admin` | Yöneticinin kullanıcı adı. |
| `--display-name <name>` | kullanıcı adı | Arayüzde gösterilen ad. |
| `--email <address>` | yok | İsteğe bağlı e-posta adresi. Verildiğinde doğrulanmış olarak saklanır. |

Başarılı olduğunda: <span class="ci-msg">Administrator '&lt;user&gt;' created.</span> (ve
<span class="ci-msg">First-run setup completed: administrator '&lt;user&gt;' created</span> günlük satırı), ardından yöneticinin yalnızca
bu sefer gösterilen **10 kurtarma kodu** yazdırılır:

```text
Administrator 'admin' created.

Recovery codes (shown only now - save them somewhere safe, e.g. a password manager or a printout):

   1. k7m2q-xr4td
   2. …
  10. …

If you forget your password, you can reset it only with one of these codes (each works once; sign-in page:
'Use a recovery code'), by another administrator, or on the server with 'contextindex reset-password'.
A reset link by e-mail exists only when e-mail (SMTP) is set up under Administration > Notifications.
```

Sonrasında web uygulaması kurulum sayfası yerine oturum açma sayfasını gösterir; kurulum token'ına artık gerek kalmaz. Betiklerde kodları
derleme günlüğü yerine gizli bilgi deponuzda saklayın.

:::info[Tarayıcıdaki kurulumun ayrıca soracağı ayarlar]

`setup-admin` yalnızca hesabı oluşturur. İlk çalıştırma kurulumunun diğer seçimleri varsayılan değerlerinde kalır: veritabanı,
CLI'nin [her zaman kullandığı](./index.md#the-database) veritabanıdır (yapılandırmayla ayarlanan, yoksa `database.json` içinde kayıtlı olan, yoksa veri dizininde SQLite) ve kalan ayarlar
daha sonra *Yönetim* altında değiştirilir. Başlangıçtan itibaren PostgreSQL kullanmak için `setup-admin` komutunu çalıştırmadan önce
hem CLI hem de web uygulaması için `ContextIndex__Database__Provider` ve `ContextIndex__Database__ConnectionString` değerlerini ayarlayın.

:::

| Mesaj | Çıkış kodu | Neden ve çözüm |
|---|---|---|
| <span class="ci-msg">error: An administrator already exists.</span> | `2` | Kurulumda zaten kullanıcılar var. Oturum açın veya `reset-password` komutunu kullanın. |
| <span class="ci-msg">error: Validation failed: password: Passwords must be at least 12 characters.</span> | `2` | Parola çok kısa. Diğer parola kuralları da aynı şekilde bildirilir, örneğin <span class="ci-msg">Passwords must use at least 4 different characters.</span> |
| <span class="ci-msg">error: Set CONTEXTINDEX_ADMIN_PASSWORD when input is redirected.</span> | `2` | İstemin gösterilebileceği bir terminal yok. |

Docker, terminal olmadan:

```bash
docker compose exec -T -e CONTEXTINDEX_ADMIN_PASSWORD='<password>' contextindex contextindex setup-admin admin
```

Terminal ile (parolayı sorar):

```bash
docker compose exec contextindex contextindex setup-admin admin --display-name "Ada Admin" --email ada@example.org
```

## setup-token {#setup-token}

Yeni bir kurulumun tek kullanımlık **kurulum token'ını** gösterir veya yeniler ([İlk çalıştırma kurulumu](../getting-started/first-run-setup#the-setup-token)).
Günlükteki token'ın süresi dolduğunda veya günlüğe erişilemediğinde kullanışlıdır.

| Komut | Etki |
|---|---|
| `contextindex setup-token` | Bir token'ın geçerli olup olmadığını bildirir: <span class="ci-msg">A setup token is valid until ….</span>, <span class="ci-msg">The last setup token has expired.</span> veya <span class="ci-msg">No setup token has been issued yet.</span>; ayrıca sunucunun token'ı nerede yazdırdığını belirtir. Yalnızca özeti saklandığından token'ın kendisi tekrar gösterilemez. |
| `contextindex setup-token --new` | Yeni bir token verir ve sunucuyla aynı çerçeveli başlıkta yazdırır (`ContextIndex:PublicBaseUrl` ayarlandığında kurulum adresiyle birlikte). Önceki token artık çalışmaz. Denetim günlüğüne `setup.token-issued` olarak kaydedilir (değeri asla kaydedilmez). |

```bash
sudo -u contextindex contextindex setup-token --new --data /var/lib/contextindex   # Linux service
docker compose exec contextindex contextindex setup-token --new                    # Docker
```

| Mesaj | Çıkış kodu | Neden |
|---|---|---|
| <span class="ci-msg">error: Setup is complete: an administrator exists, so no setup token is needed or accepted.</span> | `2` | Kurulum tamamlanmıştır; bunun yerine oturum açın. |

## reset-password {#reset-password}

Yerel bir kullanıcı için yeni parola ayarlar, **hesap kilidini kaldırır** ve başarısız oturum açma sayacını sıfırlar. Kullanıcının mevcut
oturumları kapatılır (güvenlik damgası değişir) ve sıfırlama denetim günlüğüne kaydedilir (`user.password-reset`, işlemi yapan `cli`).

Çıktı: <span class="ci-msg">Password reset; the account is unlocked and existing sessions are signed out.</span> Yerel bir hesap için
ayrıca <span class="ci-msg">At the next sign-in the user saves a new set of recovery codes (the old ones no longer work).</span> İkinci
faktörler ve geçiş anahtarları korunur; bkz. [reset-sign-in-methods](#reset-sign-in-methods).

| Mesaj | Çıkış kodu | Neden |
|---|---|---|
| <span class="ci-msg">error: Usage: contextindex reset-password &lt;user&gt;</span> | `2` | Kullanıcı adı verilmemiş. |
| <span class="ci-msg">error: User not found.</span> | `2` | Bu kullanıcı adına sahip bir kullanıcı yok (görünen ad veya e-posta değil, kullanıcı adı). |
| <span class="ci-msg">error: Passwords must be at least 12 characters.</span> | `2` | Yeni parola bir parola kuralını ihlal ediyor (birden fazla kural tek satırda listelenir). |

```bash
contextindex reset-password admin
```

PowerShell 7, parolanın kabuğun maskeli isteminden alınmasıyla (örneğin CLI için konsol bulunmayan bir uzak
oturumda):

```powershell
$env:CONTEXTINDEX_ADMIN_PASSWORD = Read-Host -Prompt "New password" -MaskInput
contextindex reset-password admin
Remove-Item Env:CONTEXTINDEX_ADMIN_PASSWORD
```

## reset-sign-in-methods {#reset-sign-in-methods}

Kullanıcı tüm ikinci faktörlerini (telefon, güvenlik anahtarı) **ve** kurtarma kodlarını kaybettiğinde ve hiçbir yönetici bu işlemi
arayüzde yapamadığında başvurulacak son çaredir ([Oturum açma yöntemlerini sıfırlama](../administration/users-and-access#reset-sign-in-methods)). Yerel bir hesabın tüm geçiş anahtarlarını ve ikinci
faktörlerini kaldırır, oturumlarını ve hatırlanan cihazlarını sonlandırır; bir sonraki oturum açmada kullanıcı yeni kurtarma kodlarını kaydeder ve
gerekiyorsa yeniden bir ikinci faktör kurar. Parola değiştirilmez. Denetim günlüğüne `user.sign-in-methods-reset` olarak kaydedilir.

Çıktı: <span class="ci-msg">The second factors and passkeys of '&lt;user&gt;' were removed; existing sessions are signed out.</span>
<span class="ci-msg">At the next sign-in the user saves a new set of recovery codes and sets up a second factor again if one is
required.</span>

| Mesaj | Çıkış kodu | Neden |
|---|---|---|
| <span class="ci-msg">error: Usage: contextindex reset-sign-in-methods &lt;user&gt;</span> | `2` | Kullanıcı adı verilmemiş. |
| <span class="ci-msg">error: User not found.</span> | `2` | Yanlış kullanıcı adı. |
| <span class="ci-msg">error: The account signs in with an identity provider; its sign-in methods are managed there.</span> | `2` | Tek oturum açma hesabı. |

## unlock {#unlock}

Parolayı değiştirmeden **oturum açma kilidini** kaldırır. 5 başarısız oturum açma girişiminden sonra hesap 15 dakika kilitlenir; `unlock`
komutu bu kilidi hemen kaldırır ve sayacı sıfırlar. Denetim günlüğüne `user.unlocked` olarak kaydedilir. Web arayüzünde yöneticiler
aynı işlemi kilitli hesabın [Kilidi aç](../administration/users-and-access.mdx#unlock-an-account) düğmesiyle yapar.

Çıktı: <span class="ci-msg">User '&lt;user&gt;' unlocked.</span> Hesap kilitli olmadığında da komut başarılı olur.

| Mesaj | Çıkış kodu | Neden |
|---|---|---|
| <span class="ci-msg">error: Usage: contextindex unlock &lt;user&gt;</span> | `2` | Kullanıcı adı verilmemiş. |
| <span class="ci-msg">error: User not found.</span> | `2` | Yanlış kullanıcı adı. |

`unlock` komutu **devre dışı bırakılmış** bir hesabı etkinleştirmez; yönetici hesabı *Yönetim → Kullanıcılar ve Erişim* altında etkinleştirir.

## Bu komutları kimler çalıştırabilir {#who-may-run-these-commands}

Veri dizinine ve veritabanına erişerek CLI çalıştırabilen herkes. Bu, tasarım gereğidir: komutlar, hiçbir yönetici oturum
açamadığında kurtarma yoludur. Veri dizinini (ve PostgreSQL kimlik bilgilerini) buna uygun şekilde koruyun; bkz.
[Güvenlik ve Denetim](../administration/security-and-audit.mdx).

## İlgili sayfalar {#related-pages}

- [İlk çalıştırma kurulumu](../getting-started/first-run-setup).
- [Parola kurtarma](../administration/password-recovery.mdx): hesaba yeniden erişmenin tüm yolları.
- [Kullanıcılar ve Erişim](../administration/users-and-access.mdx).
- [Oturum açma sorunları](../troubleshooting/sign-in-problems.mdx).
- [CLI başvurusu](./index.md): veri dizini, veritabanı ve çıkış kodları.
