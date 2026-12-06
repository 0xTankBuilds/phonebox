'use strict';
// PhoneBox interface translations for a page's photo background: its source (the Photo frame's pictures or a picture
// for this page only) and its blur (docs/APPEARANCE.md, #1328). See docs/DEVELOPMENT.md for the locale checks.
// Loads after locale-zz-night.js and uses its deep merge (check-release.py parses the literal below).
window.PhoneBoxLocaleData = Object.assign(pbNightMerge(window.PhoneBoxLocaleData || {}, {
  "en": {
    "strings": {
      "s.js.photoBgHint": "A dimmed picture behind this page: the Photo frame's pictures, or one picture for this page only",
      "s.js.photoBgSource": "Picture",
      "s.js.photoBgPhotos": "Photo frame pictures",
      "s.js.photoBgImage": "A picture for this page",
      "s.js.photoBgBlur": "Blur",
      "s.js.photoBgImageHint": "One JPEG, PNG or WEBP picture (up to 4 MB) for this page only. It is saved at once; without one the page keeps the wallpaper.",
      "s.js.photoBgSaveFirst": "Save the settings once before choosing a picture for a new page.",
      "s.js.photoBgImageSaved": "Page picture saved",
      "s.js.photoBgImageRemoved": "Page picture removed"
    }
  },
  "tr": {
    "strings": {
      "s.js.photoBgHint": "Bu sayfanın arkasında karartılmış bir resim: fotoğraf çerçevesinin resimleri veya yalnızca bu sayfaya ait bir resim",
      "s.js.photoBgSource": "Resim",
      "s.js.photoBgPhotos": "Fotoğraf çerçevesi resimleri",
      "s.js.photoBgImage": "Bu sayfaya ait bir resim",
      "s.js.photoBgBlur": "Bulanıklık",
      "s.js.photoBgImageHint": "Yalnızca bu sayfa için bir JPEG, PNG veya WEBP resmi (en fazla 4 MB). Hemen kaydedilir; resim yoksa sayfa duvar kâğıdını gösterir.",
      "s.js.photoBgSaveFirst": "Yeni bir sayfaya resim seçmeden önce ayarları bir kez kaydedin.",
      "s.js.photoBgImageSaved": "Sayfa resmi kaydedildi",
      "s.js.photoBgImageRemoved": "Sayfa resmi kaldırıldı"
    }
  },
  "de": {
    "strings": {
      "s.js.photoBgHint": "Ein abgedunkeltes Bild hinter dieser Seite: die Bilder des Fotorahmens oder ein eigenes Bild nur für diese Seite",
      "s.js.photoBgSource": "Bild",
      "s.js.photoBgPhotos": "Bilder des Fotorahmens",
      "s.js.photoBgImage": "Ein Bild für diese Seite",
      "s.js.photoBgBlur": "Weichzeichnen",
      "s.js.photoBgImageHint": "Ein JPEG-, PNG- oder WEBP-Bild (bis 4 MB) nur für diese Seite. Es wird sofort gespeichert; ohne Bild zeigt die Seite das Hintergrundbild.",
      "s.js.photoBgSaveFirst": "Speichere die Einstellungen einmal, bevor du ein Bild für eine neue Seite wählst.",
      "s.js.photoBgImageSaved": "Seitenbild gespeichert",
      "s.js.photoBgImageRemoved": "Seitenbild entfernt"
    }
  },
  "fr": {
    "strings": {
      "s.js.photoBgHint": "Une image assombrie derrière cette page : les images du cadre photo, ou une image pour cette page seulement",
      "s.js.photoBgSource": "Image",
      "s.js.photoBgPhotos": "Images du cadre photo",
      "s.js.photoBgImage": "Une image pour cette page",
      "s.js.photoBgBlur": "Flou",
      "s.js.photoBgImageHint": "Une image JPEG, PNG ou WEBP (4 Mo max.) pour cette page seulement. Elle est enregistrée tout de suite ; sans image, la page garde le fond d'écran.",
      "s.js.photoBgSaveFirst": "Enregistrez les réglages une fois avant de choisir une image pour une nouvelle page.",
      "s.js.photoBgImageSaved": "Image de la page enregistrée",
      "s.js.photoBgImageRemoved": "Image de la page supprimée"
    }
  },
  "es": {
    "strings": {
      "s.js.photoBgHint": "Una imagen oscurecida detrás de esta página: las imágenes del marco de fotos o una imagen solo para esta página",
      "s.js.photoBgSource": "Imagen",
      "s.js.photoBgPhotos": "Imágenes del marco de fotos",
      "s.js.photoBgImage": "Una imagen para esta página",
      "s.js.photoBgBlur": "Desenfoque",
      "s.js.photoBgImageHint": "Una imagen JPEG, PNG o WEBP (hasta 4 MB) solo para esta página. Se guarda al momento; sin ella, la página mantiene el fondo de pantalla.",
      "s.js.photoBgSaveFirst": "Guarda los ajustes una vez antes de elegir una imagen para una página nueva.",
      "s.js.photoBgImageSaved": "Imagen de la página guardada",
      "s.js.photoBgImageRemoved": "Imagen de la página eliminada"
    }
  },
  "it": {
    "strings": {
      "s.js.photoBgHint": "Un'immagine scurita dietro questa pagina: le immagini della cornice foto o un'immagine solo per questa pagina",
      "s.js.photoBgSource": "Immagine",
      "s.js.photoBgPhotos": "Immagini della cornice foto",
      "s.js.photoBgImage": "Un'immagine per questa pagina",
      "s.js.photoBgBlur": "Sfocatura",
      "s.js.photoBgImageHint": "Un'immagine JPEG, PNG o WEBP (fino a 4 MB) solo per questa pagina. Viene salvata subito; senza, la pagina tiene lo sfondo generale.",
      "s.js.photoBgSaveFirst": "Salva le impostazioni una volta prima di scegliere un'immagine per una pagina nuova.",
      "s.js.photoBgImageSaved": "Immagine della pagina salvata",
      "s.js.photoBgImageRemoved": "Immagine della pagina rimossa"
    }
  },
  "pt": {
    "strings": {
      "s.js.photoBgHint": "Uma imagem escurecida por trás desta página: as imagens da moldura de fotos ou uma imagem só para esta página",
      "s.js.photoBgSource": "Imagem",
      "s.js.photoBgPhotos": "Imagens da moldura de fotos",
      "s.js.photoBgImage": "Uma imagem para esta página",
      "s.js.photoBgBlur": "Desfocagem",
      "s.js.photoBgImageHint": "Uma imagem JPEG, PNG ou WEBP (até 4 MB) só para esta página. É guardada de imediato; sem ela, a página mantém o fundo.",
      "s.js.photoBgSaveFirst": "Guarde as definições uma vez antes de escolher uma imagem para uma página nova.",
      "s.js.photoBgImageSaved": "Imagem da página guardada",
      "s.js.photoBgImageRemoved": "Imagem da página removida"
    }
  },
  "pt-BR": {
    "strings": {
      "s.js.photoBgHint": "Uma imagem escurecida atrás desta página: as imagens do porta-retratos ou uma imagem só para esta página",
      "s.js.photoBgSource": "Imagem",
      "s.js.photoBgPhotos": "Imagens do porta-retratos",
      "s.js.photoBgImage": "Uma imagem para esta página",
      "s.js.photoBgBlur": "Desfoque",
      "s.js.photoBgImageHint": "Uma imagem JPEG, PNG ou WEBP (até 4 MB) só para esta página. Ela é salva na hora; sem ela, a página mantém o papel de parede.",
      "s.js.photoBgSaveFirst": "Salve as configurações uma vez antes de escolher uma imagem para uma página nova.",
      "s.js.photoBgImageSaved": "Imagem da página salva",
      "s.js.photoBgImageRemoved": "Imagem da página removida"
    }
  },
  "ro": {
    "strings": {
      "s.js.photoBgHint": "O imagine întunecată în spatele acestei pagini: imaginile ramei foto sau o imagine doar pentru această pagină",
      "s.js.photoBgSource": "Imagine",
      "s.js.photoBgPhotos": "Imaginile ramei foto",
      "s.js.photoBgImage": "O imagine pentru această pagină",
      "s.js.photoBgBlur": "Estompare",
      "s.js.photoBgImageHint": "O imagine JPEG, PNG sau WEBP (până la 4 MB) doar pentru această pagină. Se salvează imediat; fără ea, pagina păstrează imaginea de fundal.",
      "s.js.photoBgSaveFirst": "Salvează setările o dată înainte de a alege o imagine pentru o pagină nouă.",
      "s.js.photoBgImageSaved": "Imaginea paginii a fost salvată",
      "s.js.photoBgImageRemoved": "Imaginea paginii a fost eliminată"
    }
  },
  "nl": {
    "strings": {
      "s.js.photoBgHint": "Een gedimde afbeelding achter deze pagina: de afbeeldingen van de fotolijst of één afbeelding alleen voor deze pagina",
      "s.js.photoBgSource": "Afbeelding",
      "s.js.photoBgPhotos": "Afbeeldingen van de fotolijst",
      "s.js.photoBgImage": "Een afbeelding voor deze pagina",
      "s.js.photoBgBlur": "Vervaging",
      "s.js.photoBgImageHint": "Eén JPEG-, PNG- of WEBP-afbeelding (tot 4 MB) alleen voor deze pagina. Wordt meteen opgeslagen; zonder afbeelding houdt de pagina de achtergrond.",
      "s.js.photoBgSaveFirst": "Sla de instellingen één keer op voordat je een afbeelding voor een nieuwe pagina kiest.",
      "s.js.photoBgImageSaved": "Pagina-afbeelding opgeslagen",
      "s.js.photoBgImageRemoved": "Pagina-afbeelding verwijderd"
    }
  },
  "pl": {
    "strings": {
      "s.js.photoBgHint": "Przyciemniony obraz za tą stroną: obrazy z ramki na zdjęcia albo jeden obraz tylko dla tej strony",
      "s.js.photoBgSource": "Obraz",
      "s.js.photoBgPhotos": "Obrazy z ramki na zdjęcia",
      "s.js.photoBgImage": "Obraz dla tej strony",
      "s.js.photoBgBlur": "Rozmycie",
      "s.js.photoBgImageHint": "Jeden obraz JPEG, PNG lub WEBP (do 4 MB) tylko dla tej strony. Zapisuje się od razu; bez niego strona zachowuje tapetę.",
      "s.js.photoBgSaveFirst": "Zapisz ustawienia raz, zanim wybierzesz obraz dla nowej strony.",
      "s.js.photoBgImageSaved": "Obraz strony zapisany",
      "s.js.photoBgImageRemoved": "Obraz strony usunięty"
    }
  },
  "ru": {
    "strings": {
      "s.js.photoBgHint": "Затемнённое изображение за этой страницей: изображения фоторамки или одно изображение только для этой страницы",
      "s.js.photoBgSource": "Изображение",
      "s.js.photoBgPhotos": "Изображения фоторамки",
      "s.js.photoBgImage": "Изображение для этой страницы",
      "s.js.photoBgBlur": "Размытие",
      "s.js.photoBgImageHint": "Одно изображение JPEG, PNG или WEBP (до 4 МБ) только для этой страницы. Сохраняется сразу; без него на странице остаются обои.",
      "s.js.photoBgSaveFirst": "Сохраните настройки один раз, прежде чем выбрать изображение для новой страницы.",
      "s.js.photoBgImageSaved": "Изображение страницы сохранено",
      "s.js.photoBgImageRemoved": "Изображение страницы удалено"
    }
  },
  "el": {
    "strings": {
      "s.js.photoBgHint": "Μια σκουρόχρωμη εικόνα πίσω από αυτή τη σελίδα: οι εικόνες της κορνίζας φωτογραφιών ή μία εικόνα μόνο για αυτή τη σελίδα",
      "s.js.photoBgSource": "Εικόνα",
      "s.js.photoBgPhotos": "Εικόνες της κορνίζας",
      "s.js.photoBgImage": "Μια εικόνα για αυτή τη σελίδα",
      "s.js.photoBgBlur": "Θόλωση",
      "s.js.photoBgImageHint": "Μία εικόνα JPEG, PNG ή WEBP (έως 4 MB) μόνο για αυτή τη σελίδα. Αποθηκεύεται αμέσως· χωρίς αυτή, η σελίδα κρατά την ταπετσαρία.",
      "s.js.photoBgSaveFirst": "Αποθηκεύστε τις ρυθμίσεις μία φορά πριν επιλέξετε εικόνα για νέα σελίδα.",
      "s.js.photoBgImageSaved": "Η εικόνα της σελίδας αποθηκεύτηκε",
      "s.js.photoBgImageRemoved": "Η εικόνα της σελίδας αφαιρέθηκε"
    }
  },
  "vi": {
    "strings": {
      "s.js.photoBgHint": "Một ảnh làm tối phía sau trang này: ảnh của khung ảnh, hoặc một ảnh riêng cho trang này",
      "s.js.photoBgSource": "Ảnh",
      "s.js.photoBgPhotos": "Ảnh của khung ảnh",
      "s.js.photoBgImage": "Một ảnh cho trang này",
      "s.js.photoBgBlur": "Làm mờ",
      "s.js.photoBgImageHint": "Một ảnh JPEG, PNG hoặc WEBP (tối đa 4 MB) chỉ cho trang này. Ảnh được lưu ngay; nếu không có, trang giữ hình nền chung.",
      "s.js.photoBgSaveFirst": "Hãy lưu cài đặt một lần trước khi chọn ảnh cho trang mới.",
      "s.js.photoBgImageSaved": "Đã lưu ảnh của trang",
      "s.js.photoBgImageRemoved": "Đã xóa ảnh của trang"
    }
  },
  "zh": {
    "strings": {
      "s.js.photoBgHint": "此页面后方的变暗图片：相框的图片，或仅用于此页面的一张图片",
      "s.js.photoBgSource": "图片",
      "s.js.photoBgPhotos": "相框图片",
      "s.js.photoBgImage": "此页面专用图片",
      "s.js.photoBgBlur": "模糊",
      "s.js.photoBgImageHint": "仅用于此页面的一张 JPEG、PNG 或 WEBP 图片（最大 4 MB）。会立即保存；没有图片时，此页面保留壁纸。",
      "s.js.photoBgSaveFirst": "为新页面选择图片前，请先保存一次设置。",
      "s.js.photoBgImageSaved": "页面图片已保存",
      "s.js.photoBgImageRemoved": "页面图片已移除"
    }
  },
  "ja": {
    "strings": {
      "s.js.photoBgHint": "このページの後ろに表示する暗くした画像：フォトフレームの画像、またはこのページ専用の1枚の画像",
      "s.js.photoBgSource": "画像",
      "s.js.photoBgPhotos": "フォトフレームの画像",
      "s.js.photoBgImage": "このページ専用の画像",
      "s.js.photoBgBlur": "ぼかし",
      "s.js.photoBgImageHint": "このページ専用の JPEG、PNG、WEBP 画像 1 枚（4 MB まで）。すぐに保存されます。画像がない場合は壁紙のままです。",
      "s.js.photoBgSaveFirst": "新しいページに画像を選ぶ前に、設定を一度保存してください。",
      "s.js.photoBgImageSaved": "ページの画像を保存しました",
      "s.js.photoBgImageRemoved": "ページの画像を削除しました"
    }
  },
  "ko": {
    "strings": {
      "s.js.photoBgHint": "이 페이지 뒤에 어둡게 표시되는 사진: 액자의 사진 또는 이 페이지 전용 사진 한 장",
      "s.js.photoBgSource": "사진",
      "s.js.photoBgPhotos": "액자 사진",
      "s.js.photoBgImage": "이 페이지 전용 사진",
      "s.js.photoBgBlur": "흐림",
      "s.js.photoBgImageHint": "이 페이지에만 쓰는 JPEG, PNG 또는 WEBP 사진 한 장(최대 4 MB). 바로 저장되며, 없으면 페이지에 배경화면이 유지됩니다.",
      "s.js.photoBgSaveFirst": "새 페이지의 사진을 고르기 전에 설정을 한 번 저장하세요.",
      "s.js.photoBgImageSaved": "페이지 사진을 저장했습니다",
      "s.js.photoBgImageRemoved": "페이지 사진을 삭제했습니다"
    }
  },
  "id": {
    "strings": {
      "s.js.photoBgHint": "Gambar yang diredupkan di belakang halaman ini: gambar bingkai foto, atau satu gambar khusus halaman ini",
      "s.js.photoBgSource": "Gambar",
      "s.js.photoBgPhotos": "Gambar bingkai foto",
      "s.js.photoBgImage": "Gambar untuk halaman ini",
      "s.js.photoBgBlur": "Buram",
      "s.js.photoBgImageHint": "Satu gambar JPEG, PNG, atau WEBP (maks. 4 MB) khusus halaman ini. Langsung disimpan; tanpa gambar, halaman tetap memakai wallpaper.",
      "s.js.photoBgSaveFirst": "Simpan pengaturan sekali sebelum memilih gambar untuk halaman baru.",
      "s.js.photoBgImageSaved": "Gambar halaman disimpan",
      "s.js.photoBgImageRemoved": "Gambar halaman dihapus"
    }
  },
  "th": {
    "strings": {
      "s.js.photoBgHint": "ภาพที่หรี่ลงด้านหลังหน้านี้: ภาพจากกรอบรูป หรือภาพเดียวสำหรับหน้านี้เท่านั้น",
      "s.js.photoBgSource": "ภาพ",
      "s.js.photoBgPhotos": "ภาพจากกรอบรูป",
      "s.js.photoBgImage": "ภาพสำหรับหน้านี้",
      "s.js.photoBgBlur": "ความเบลอ",
      "s.js.photoBgImageHint": "ภาพ JPEG, PNG หรือ WEBP หนึ่งภาพ (ไม่เกิน 4 MB) สำหรับหน้านี้เท่านั้น บันทึกทันที หากไม่มีภาพ หน้านี้จะใช้วอลเปเปอร์",
      "s.js.photoBgSaveFirst": "บันทึกการตั้งค่าหนึ่งครั้งก่อนเลือกภาพให้หน้าใหม่",
      "s.js.photoBgImageSaved": "บันทึกภาพของหน้าแล้ว",
      "s.js.photoBgImageRemoved": "ลบภาพของหน้าแล้ว"
    }
  },
  "uk": {
    "strings": {
      "s.js.photoBgHint": "Затемнене зображення за цією сторінкою: зображення фоторамки або одне зображення лише для цієї сторінки",
      "s.js.photoBgSource": "Зображення",
      "s.js.photoBgPhotos": "Зображення фоторамки",
      "s.js.photoBgImage": "Зображення для цієї сторінки",
      "s.js.photoBgBlur": "Розмиття",
      "s.js.photoBgImageHint": "Одне зображення JPEG, PNG або WEBP (до 4 МБ) лише для цієї сторінки. Зберігається одразу; без нього сторінка лишає шпалери.",
      "s.js.photoBgSaveFirst": "Збережіть налаштування один раз, перш ніж вибрати зображення для нової сторінки.",
      "s.js.photoBgImageSaved": "Зображення сторінки збережено",
      "s.js.photoBgImageRemoved": "Зображення сторінки видалено"
    }
  },
  "hi": {
    "strings": {
      "s.js.photoBgHint": "इस पेज के पीछे एक धुंधली की गई तस्वीर: फ़ोटो फ़्रेम की तस्वीरें, या सिर्फ़ इस पेज के लिए एक तस्वीर",
      "s.js.photoBgSource": "तस्वीर",
      "s.js.photoBgPhotos": "फ़ोटो फ़्रेम की तस्वीरें",
      "s.js.photoBgImage": "इस पेज के लिए एक तस्वीर",
      "s.js.photoBgBlur": "धुंधलापन",
      "s.js.photoBgImageHint": "सिर्फ़ इस पेज के लिए एक JPEG, PNG या WEBP तस्वीर (4 MB तक)। यह तुरंत सहेजी जाती है; इसके बिना पेज पर वॉलपेपर रहता है।",
      "s.js.photoBgSaveFirst": "नए पेज के लिए तस्वीर चुनने से पहले सेटिंग्स एक बार सहेजें।",
      "s.js.photoBgImageSaved": "पेज की तस्वीर सहेजी गई",
      "s.js.photoBgImageRemoved": "पेज की तस्वीर हटाई गई"
    }
  },
  "cs": {
    "strings": {
      "s.js.photoBgHint": "Ztmavený obrázek za touto stránkou: obrázky fotorámečku, nebo jeden obrázek jen pro tuto stránku",
      "s.js.photoBgSource": "Obrázek",
      "s.js.photoBgPhotos": "Obrázky fotorámečku",
      "s.js.photoBgImage": "Obrázek pro tuto stránku",
      "s.js.photoBgBlur": "Rozmazání",
      "s.js.photoBgImageHint": "Jeden obrázek JPEG, PNG nebo WEBP (do 4 MB) jen pro tuto stránku. Uloží se hned; bez něj si stránka ponechá tapetu.",
      "s.js.photoBgSaveFirst": "Než vyberete obrázek pro novou stránku, jednou uložte nastavení.",
      "s.js.photoBgImageSaved": "Obrázek stránky uložen",
      "s.js.photoBgImageRemoved": "Obrázek stránky odebrán"
    }
  },
  "ar": {
    "strings": {
      "s.js.photoBgHint": "صورة معتمة خلف هذه الصفحة: صور إطار الصور، أو صورة واحدة لهذه الصفحة فقط",
      "s.js.photoBgSource": "الصورة",
      "s.js.photoBgPhotos": "صور إطار الصور",
      "s.js.photoBgImage": "صورة لهذه الصفحة",
      "s.js.photoBgBlur": "التمويه",
      "s.js.photoBgImageHint": "صورة واحدة بصيغة JPEG أو PNG أو WEBP (حتى 4 ميغابايت) لهذه الصفحة فقط. تُحفظ فورًا؛ وبدونها تبقى خلفية الشاشة العامة.",
      "s.js.photoBgSaveFirst": "احفظ الإعدادات مرة واحدة قبل اختيار صورة لصفحة جديدة.",
      "s.js.photoBgImageSaved": "تم حفظ صورة الصفحة",
      "s.js.photoBgImageRemoved": "تمت إزالة صورة الصفحة"
    }
  },
  "zh-Hant": {
    "strings": {
      "s.js.photoBgHint": "此頁面後方的變暗圖片：相框的圖片，或僅用於此頁面的一張圖片",
      "s.js.photoBgSource": "圖片",
      "s.js.photoBgPhotos": "相框圖片",
      "s.js.photoBgImage": "此頁面專用圖片",
      "s.js.photoBgBlur": "模糊",
      "s.js.photoBgImageHint": "僅用於此頁面的一張 JPEG、PNG 或 WEBP 圖片（最大 4 MB）。會立即儲存；沒有圖片時，此頁面保留桌布。",
      "s.js.photoBgSaveFirst": "為新頁面選擇圖片前，請先儲存一次設定。",
      "s.js.photoBgImageSaved": "頁面圖片已儲存",
      "s.js.photoBgImageRemoved": "頁面圖片已移除"
    }
  }
}));
