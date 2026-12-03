# TEPAGA!

Tepaga chiqish (platforma) o'yini, 8 kishigacha internet orqali birga o'ynaladi. Asosiy yo'l taxminan 300 metr:
qutilar, quvurlar, po'lat to'sinlar, uchib turgan toshlar, tom yopmalari va ulkan qo'ziqorinlar; yo'lda ajdarlar.

Brauzerda o'ynash: https://only-up-ten.vercel.app

Topshirish hujjatlari: [hisobot](Hujjatlar/Hisobot.pdf), [taqdimot](Hujjatlar/Taqdimot.pdf).

![Menyu](Hujjatlar/rasmlar/menyu.png)

## Rejimlar

| Rejim | Qanday o'ynaladi |
|---|---|
| Classic | Cho'qqiga chiqish. Natija umumiy reytingga yoziladi. |
| Flood | 30 soniyadan keyin suv ko'tariladi. Suv yetsa mag'lubiyat. Muz kristali suvni 10 soniya to'xtatadi. |
| Chain | Faqat 2 o'yinchi, zanjir bilan bog'langan. Flood bilan birga bo'lsa, biri cho'ksa ikkalasi yutqazadi. |

## Boshqaruv

| Amal | Klaviatura va sichqoncha |
|---|---|
| Yurish | W A S D yoki strelkalar |
| Yugurish | Left Shift |
| Sakrash | Space yoki sichqoncha g'ildiragi |
| Kamera | Sichqoncha |
| Pauza | F yoki Esc |

Gamepad va telefon ekran tugmalari ham ishlaydi.

## Unity versiyasi va ishga tushirish

- Unity **6000.6.2f1**, Universal Render Pipeline, Input System.
- Loyihani Unity Hub'da oching, `Assets/Scenes/MainMenu.unity` sahnasida **Play** bosing.
- Build: menyuda **Only Up > Build > Web / Android / Linux**.

### Yakka o'yin
Nik kiriting, personaj tanlang, rejimni tanlang (**Mode**) va **Start** bosing.

### Tarmoqda o'ynash
1. Birinchi o'yinchi (**host**): **Play with friends > Create room**. Xona kodi chiqadi.
2. Boshqalar: **Play with friends**, kodni kiritib qo'shiladi.
3. Lobbida host rejimni tanlaydi (**Mode**, **Chain**).
4. Qolganlar **I'm ready**, host **Start race** bosadi.

Bitta kompyuterda sinash uchun brauzerda ikkita alohida oynani oching. Internet kerak (Unity Relay).

## Skrinshotlar

| Flood | Zanjir |
|---|---|
| ![Flood](Hujjatlar/rasmlar/toshqin.png) | ![Zanjir](Hujjatlar/rasmlar/zanjir.png) |
| ![Lobbi](Hujjatlar/rasmlar/lobbi.png) | ![Reyting](Hujjatlar/rasmlar/reyting.png) |

## Web versiyani joylash
**Only Up > Build > Web** (natija `Builds/Web`), keyin shu papka istalgan statik hostingga yuklanadi
(hozir Vercel). Reyting qoidalari: `Firebase` papkasida `firebase deploy --only firestore:rules`.

## Reyting va Google kirish
- Reytingda avval balandlik, teng balandlikda vaqt hisobga olinadi. 10 metrdan boshlab yoziladi.
  Flood, zanjir va yashirin kod ishlatilgan o'yinlar kirmaydi.
- Google bilan kirish ixtiyoriy va faqat brauzer versiyasida. Firebase konsolida Google provayderi yoqilgan
  va sayt manzili "Authorized domains" ro'yxatida bo'lishi kerak.

## Testlar
`Window > General > Test Runner > PlayMode`. Buyruq qatorida `-buildTarget WebGL` bilan ishga tushiriladi.
Tarmoq testlari bitta kompyuterda (127.0.0.1) ishlaydi.

## Papkalar
- `Assets/Scripts/Runtime` - o'yin kodi (`Net` - tarmoq, `UI` - interfeys, `Flood`, `Chain`)
- `Assets/Scripts/Editor` - xarita, personaj va tovushlarni koddan yaratuvchi vositalar, build
- `Assets/Tests/PlayMode` - avtomatik testlar
- `Firebase` - reyting bazasi qoidalari
- `Hujjatlar` - hisobot va taqdimot
