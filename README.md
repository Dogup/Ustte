# Üstte

Üstte, Windows’ta bir pencereyi diğerlerinin üzerinde tutar. Saydamlığı ayarlayabilir, tıklamaları alttaki uygulamaya geçirebilir veya ekrandaki bir anı referans olarak sabitleyebilirsiniz.

**[Windows x64 için indir · ZIP](https://github.com/Dogup/Ustte/releases/download/v2.1.0/Ustte-2.1-Windows-x64.zip)** · [Sürümler](https://github.com/Dogup/Ustte/releases) · [English](#english)

ZIP’i çıkarıp `Ustte.exe` dosyasını açın. Kurulum veya yönetici izni gerekmez. Uygulama dijital olarak imzalanmamıştır.

## İlk kullanım

- **Pencere seç** düğmesine tıklayıp hedefi seçin veya düğmeyi pencereye sürükleyin. Görünürlüğü %20 ile %100 arasında ayarlayın.
- **Tıklama geçişi** açıksa fare tıklamaları alttaki uygulamaya gider. Sabit pencereyi yeniden taşımak veya boyutlandırmak için bu ayarı kapatın.
- **Ctrl+Alt+F6** imlecin bulunduğu ekranı yakalar. Referans görüntüsü ilk kez sol ortada açılır. Alttaki uygulamayı kullanmaya devam edebilirsiniz. Görüntü ayarlarından konumu, boyutu, kaynağı ve kısayolu değiştirebilirsiniz.

| Kısayol | İşlev |
| --- | --- |
| Ctrl+Alt+Space | Ekrandan pencere seç |
| Ctrl+Alt+F6 | Referans görüntüsü al (varsayılan) |
| Ctrl+Alt+F7 | Paneli geri getir |
| Ctrl+Alt+F8 | Öndeki pencereyi sabitle veya bırak |
| Ctrl+Alt+F9 | Seçili sabit pencerenin tıklama geçişini değiştir |
| Ctrl+Alt+F10 | Tüm sabit pencereleri bırak ve paneli aç |
| Ctrl+Alt+F11 | İmleç altındaki sabit pencereyi bırak |

Görüntüler bellekte tutulur. Üstte bunları dosyaya kaydetmez veya ağ üzerinden göndermez. Ayarlar `%LOCALAPPDATA%\Ustte\capture-v1.txt` dosyasında saklanır. Ekranınızı paylaşırken referans görüntüsünün de görünebileceğini unutmayın.

Bazı oyunlar özel tam ekranda katmanları veya ekran yakalamayı desteklemeyebilir. Kenarlıksız pencere modunu deneyebilirsiniz.

[Kullanım](KULLANIM.txt) · [Görüntü ayarları](EKRAN-GORUNTUSU.txt) · [Pencere seçimi](PENCERE-SECIMI-VE-MINI.txt) · [OLED kaydırma](ERISIM-VE-OLED.txt) · [Testler ve sınırlar](KONTROLLER.txt)

## Kaynaktan derleme

Windows x64 üzerinde .NET Framework 4.x C# derleyicisi ve PowerShell gerekir. Depo klasöründe çalıştırın.

```powershell
.\build.ps1
```

Çıktı tek bir `Ustte.exe` dosyasıdır. Özgün simgeler olmadan derlemek için `-Unbranded` kullanın. Testler ayrı bir dosyaya derlenir.

```powershell
.\build.ps1 -Tests
Start-Process .\Ustte.Tests.exe -ArgumentList '--capture-headless-self-test', 'kontrol.log' -Wait
Get-Content .\kontrol.log
```

## Lisans

[MIT](LICENSE). Üstte’yi ticari projeler dahil kullanabilir, değiştirebilir ve dağıtabilirsiniz. Kopyalarda telif ve lisans bildirimini koruyun.

## English

Üstte is a portable Windows x64 utility for keeping windows on top, adjusting opacity and passing clicks through to the app below. The interface is in Turkish.

[Download the Windows ZIP](https://github.com/Dogup/Ustte/releases/download/v2.1.0/Ustte-2.1-Windows-x64.zip), extract it and run `Ustte.exe`. The executable is unsigned. No installation or administrator privileges are required.

Use **Ctrl+Alt+Space** to pick a window, **Ctrl+Alt+F6** to pin a screenshot of the display under the pointer, **Ctrl+Alt+F7** to reopen the panel and **Ctrl+Alt+F10** to release all pinned windows. Screenshots stay in memory. Exclusive fullscreen games may limit capture or overlays.

Build with `.\build.ps1` on Windows x64 using the .NET Framework 4.x C# compiler. Released under the [MIT License](LICENSE).
