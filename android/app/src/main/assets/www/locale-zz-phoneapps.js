// PhoneBox interface translations for the Apps (this device) widget (#1201). See docs/DEVELOPMENT.md for the locale checks.
// Merged deeply into the other packs: a plain top-level assign would replace whole language entries.
function pbPhoneAppsMerge(prev, extra) {
  const next = { ...prev };
  for (const [lang, pack] of Object.entries(extra)) {
    const old = next[lang] || {};
    next[lang] = {
      ...old,
      ...(pack.strings && { strings: { ...old.strings, ...pack.strings } }),
      ...(pack.catalog && { catalog: { ...old.catalog, ...pack.catalog } }),
      ...(pack.panel && { panel: { ...old.panel, ...pack.panel } }),
    };
  }
  return next;
}
window.PhoneBoxLocaleData = Object.assign(pbPhoneAppsMerge(window.PhoneBoxLocaleData || {}, {
  "en": {
    "strings": {
      "phoneapps.needsApp": "Open this page in the PhoneBox app to see the device's apps",
      "phoneapps.updateApp": "Update the PhoneBox app on this device to see its apps"
    }
  },
  "tr": {
    "strings": {
      "phoneapps.needsApp": "Cihazın uygulamalarını görmek için bu sayfayı PhoneBox uygulamasında aç",
      "phoneapps.updateApp": "Uygulamalarını görmek için bu cihazdaki PhoneBox uygulamasını güncelle"
    },
    "catalog": {
      "Apps (this device)": "Uygulamalar (bu cihaz)",
      "Apps to show, by name or part of it, separated by commas (empty = all)": "Gösterilecek uygulamalar, adıyla veya adının bir kısmıyla, virgülle ayrılmış (boş = tümü)",
      "Launchable apps on this device, with search; tap one to open it. The list and icons come from the device and stay on it.": "Bu cihazdaki başlatılabilir uygulamalar, aramayla; açmak için birine dokunun. Liste ve simgeler cihazdan gelir ve cihazda kalır.",
      "Apps": "Uygulamalar",
      "Launchable apps on this device, tap to open. A good first page when the panel is the home screen.": "Bu cihazdaki başlatılabilir uygulamalar; açmak için dokunun. Panel ana ekran olduğunda iyi bir ilk sayfa."
    }
  },
  "de": {
    "strings": {
      "phoneapps.needsApp": "Öffne diese Seite in der PhoneBox-App, um die Apps des Geräts zu sehen",
      "phoneapps.updateApp": "Aktualisiere die PhoneBox-App auf diesem Gerät, um seine Apps zu sehen"
    },
    "catalog": {
      "Apps (this device)": "Apps (dieses Gerät)",
      "Apps to show, by name or part of it, separated by commas (empty = all)": "Anzuzeigende Apps, nach Name oder einem Teil davon, durch Kommas getrennt (leer = alle)",
      "Launchable apps on this device, with search; tap one to open it. The list and icons come from the device and stay on it.": "Startbare Apps auf diesem Gerät, mit Suche; tippe auf eine, um sie zu öffnen. Liste und Symbole kommen vom Gerät und bleiben dort.",
      "Apps": "Apps",
      "Launchable apps on this device, tap to open. A good first page when the panel is the home screen.": "Startbare Apps auf diesem Gerät, zum Öffnen antippen. Eine gute erste Seite, wenn das Panel der Startbildschirm ist."
    }
  },
  "fr": {
    "strings": {
      "phoneapps.needsApp": "Ouvrez cette page dans l’app PhoneBox pour voir les applications de l’appareil",
      "phoneapps.updateApp": "Mettez à jour l’app PhoneBox sur cet appareil pour voir ses applications"
    },
    "catalog": {
      "Apps (this device)": "Applications (cet appareil)",
      "Apps to show, by name or part of it, separated by commas (empty = all)": "Applications à afficher, par nom ou partie du nom, séparées par des virgules (vide = toutes)",
      "Launchable apps on this device, with search; tap one to open it. The list and icons come from the device and stay on it.": "Les applications lançables de cet appareil, avec recherche ; touchez-en une pour l’ouvrir. La liste et les icônes viennent de l’appareil et y restent.",
      "Apps": "Applications",
      "Launchable apps on this device, tap to open. A good first page when the panel is the home screen.": "Les applications lançables de cet appareil, touchez pour ouvrir. Une bonne première page quand le panneau est l’écran d’accueil."
    }
  },
  "es": {
    "strings": {
      "phoneapps.needsApp": "Abre esta página en la app PhoneBox para ver las aplicaciones del dispositivo",
      "phoneapps.updateApp": "Actualiza la app PhoneBox en este dispositivo para ver sus aplicaciones"
    },
    "catalog": {
      "Apps (this device)": "Aplicaciones (este dispositivo)",
      "Apps to show, by name or part of it, separated by commas (empty = all)": "Apps que mostrar, por nombre o parte de él, separadas por comas (vacío = todas)",
      "Launchable apps on this device, with search; tap one to open it. The list and icons come from the device and stay on it.": "Las aplicaciones que se pueden abrir en este dispositivo, con búsqueda; toca una para abrirla. La lista y los iconos vienen del dispositivo y se quedan en él.",
      "Apps": "Aplicaciones",
      "Launchable apps on this device, tap to open. A good first page when the panel is the home screen.": "Las aplicaciones de este dispositivo, toca para abrir. Una buena primera página cuando el panel es la pantalla de inicio."
    }
  },
  "it": {
    "strings": {
      "phoneapps.needsApp": "Apri questa pagina nell’app PhoneBox per vedere le app del dispositivo",
      "phoneapps.updateApp": "Aggiorna l’app PhoneBox su questo dispositivo per vederne le app"
    },
    "catalog": {
      "Apps (this device)": "App (questo dispositivo)",
      "Apps to show, by name or part of it, separated by commas (empty = all)": "App da mostrare, per nome o parte di esso, separate da virgole (vuoto = tutte)",
      "Launchable apps on this device, with search; tap one to open it. The list and icons come from the device and stay on it.": "Le app avviabili di questo dispositivo, con ricerca; tocca un’app per aprirla. L’elenco e le icone vengono dal dispositivo e restano lì.",
      "Apps": "App",
      "Launchable apps on this device, tap to open. A good first page when the panel is the home screen.": "Le app avviabili di questo dispositivo, tocca per aprire. Una buona prima pagina quando il pannello è la schermata Home."
    }
  },
  "pt": {
    "strings": {
      "phoneapps.needsApp": "Abra esta página na app PhoneBox para ver as aplicações do dispositivo",
      "phoneapps.updateApp": "Atualize a app PhoneBox neste dispositivo para ver as suas aplicações"
    },
    "catalog": {
      "Apps (this device)": "Aplicações (este dispositivo)",
      "Apps to show, by name or part of it, separated by commas (empty = all)": "Aplicações a mostrar, pelo nome ou parte dele, separadas por vírgulas (vazio = todas)",
      "Launchable apps on this device, with search; tap one to open it. The list and icons come from the device and stay on it.": "As aplicações que se podem abrir neste dispositivo, com pesquisa; toque numa para a abrir. A lista e os ícones vêm do dispositivo e ficam nele.",
      "Apps": "Aplicações",
      "Launchable apps on this device, tap to open. A good first page when the panel is the home screen.": "As aplicações deste dispositivo, toque para abrir. Uma boa primeira página quando o painel é o ecrã principal."
    }
  },
  "pt-BR": {
    "strings": {
      "phoneapps.needsApp": "Abra esta página no app PhoneBox para ver os apps do dispositivo",
      "phoneapps.updateApp": "Atualize o app PhoneBox neste dispositivo para ver os apps dele"
    },
    "catalog": {
      "Apps (this device)": "Apps (este dispositivo)",
      "Apps to show, by name or part of it, separated by commas (empty = all)": "Apps a mostrar, pelo nome ou parte dele, separados por vírgulas (vazio = todos)",
      "Launchable apps on this device, with search; tap one to open it. The list and icons come from the device and stay on it.": "Os apps que podem ser abertos neste dispositivo, com busca; toque em um para abri-lo. A lista e os ícones vêm do dispositivo e ficam nele.",
      "Apps": "Apps",
      "Launchable apps on this device, tap to open. A good first page when the panel is the home screen.": "Os apps deste dispositivo, toque para abrir. Uma boa primeira página quando o painel é a tela inicial."
    }
  },
  "ro": {
    "strings": {
      "phoneapps.needsApp": "Deschide această pagină în aplicația PhoneBox ca să vezi aplicațiile dispozitivului",
      "phoneapps.updateApp": "Actualizează aplicația PhoneBox de pe acest dispozitiv ca să-i vezi aplicațiile"
    },
    "catalog": {
      "Apps (this device)": "Aplicații (acest dispozitiv)",
      "Apps to show, by name or part of it, separated by commas (empty = all)": "Aplicații de afișat, după nume sau o parte din el, separate prin virgule (gol = toate)",
      "Launchable apps on this device, with search; tap one to open it. The list and icons come from the device and stay on it.": "Aplicațiile care pot fi pornite pe acest dispozitiv, cu căutare; atinge una ca s-o deschizi. Lista și pictogramele vin de pe dispozitiv și rămân pe el.",
      "Apps": "Aplicații",
      "Launchable apps on this device, tap to open. A good first page when the panel is the home screen.": "Aplicațiile acestui dispozitiv, atinge pentru a deschide. O primă pagină bună când panoul este ecranul de pornire."
    }
  },
  "nl": {
    "strings": {
      "phoneapps.needsApp": "Open deze pagina in de PhoneBox-app om de apps van het apparaat te zien",
      "phoneapps.updateApp": "Werk de PhoneBox-app op dit apparaat bij om zijn apps te zien"
    },
    "catalog": {
      "Apps (this device)": "Apps (dit apparaat)",
      "Apps to show, by name or part of it, separated by commas (empty = all)": "Te tonen apps, op naam of een deel ervan, gescheiden door komma's (leeg = alle)",
      "Launchable apps on this device, with search; tap one to open it. The list and icons come from the device and stay on it.": "De apps op dit apparaat die je kunt starten, met zoeken; tik op een app om hem te openen. De lijst en de pictogrammen komen van het apparaat en blijven daar.",
      "Apps": "Apps",
      "Launchable apps on this device, tap to open. A good first page when the panel is the home screen.": "De apps op dit apparaat, tik om te openen. Een goede eerste pagina als het paneel het startscherm is."
    }
  },
  "pl": {
    "strings": {
      "phoneapps.needsApp": "Otwórz tę stronę w aplikacji PhoneBox, aby zobaczyć aplikacje urządzenia",
      "phoneapps.updateApp": "Zaktualizuj aplikację PhoneBox na tym urządzeniu, aby zobaczyć jego aplikacje"
    },
    "catalog": {
      "Apps (this device)": "Aplikacje (to urządzenie)",
      "Apps to show, by name or part of it, separated by commas (empty = all)": "Aplikacje do pokazania, według nazwy lub jej części, rozdzielone przecinkami (puste = wszystkie)",
      "Launchable apps on this device, with search; tap one to open it. The list and icons come from the device and stay on it.": "Aplikacje, które można uruchomić na tym urządzeniu, z wyszukiwaniem; dotknij jednej, aby ją otworzyć. Lista i ikony pochodzą z urządzenia i na nim zostają.",
      "Apps": "Aplikacje",
      "Launchable apps on this device, tap to open. A good first page when the panel is the home screen.": "Aplikacje tego urządzenia, dotknij, aby otworzyć. Dobra pierwsza strona, gdy panel jest ekranem głównym."
    }
  },
  "ru": {
    "strings": {
      "phoneapps.needsApp": "Откройте эту страницу в приложении PhoneBox, чтобы увидеть приложения устройства",
      "phoneapps.updateApp": "Обновите приложение PhoneBox на этом устройстве, чтобы увидеть его приложения"
    },
    "catalog": {
      "Apps (this device)": "Приложения (это устройство)",
      "Apps to show, by name or part of it, separated by commas (empty = all)": "Какие приложения показывать, по названию или его части, через запятую (пусто = все)",
      "Launchable apps on this device, with search; tap one to open it. The list and icons come from the device and stay on it.": "Приложения этого устройства, которые можно запустить, с поиском; нажмите на приложение, чтобы открыть его. Список и значки берутся с устройства и остаются на нём.",
      "Apps": "Приложения",
      "Launchable apps on this device, tap to open. A good first page when the panel is the home screen.": "Приложения этого устройства, нажмите, чтобы открыть. Хорошая первая страница, когда панель служит главным экраном."
    }
  },
  "el": {
    "strings": {
      "phoneapps.needsApp": "Άνοιξε αυτή τη σελίδα στην εφαρμογή PhoneBox για να δεις τις εφαρμογές της συσκευής",
      "phoneapps.updateApp": "Ενημέρωσε την εφαρμογή PhoneBox σε αυτή τη συσκευή για να δεις τις εφαρμογές της"
    },
    "catalog": {
      "Apps (this device)": "Εφαρμογές (αυτή η συσκευή)",
      "Apps to show, by name or part of it, separated by commas (empty = all)": "Εφαρμογές προς εμφάνιση, με το όνομα ή μέρος του, χωρισμένες με κόμματα (κενό = όλες)",
      "Launchable apps on this device, with search; tap one to open it. The list and icons come from the device and stay on it.": "Οι εφαρμογές αυτής της συσκευής που ανοίγουν, με αναζήτηση· πάτα μία για να ανοίξει. Η λίστα και τα εικονίδια έρχονται από τη συσκευή και μένουν σε αυτή.",
      "Apps": "Εφαρμογές",
      "Launchable apps on this device, tap to open. A good first page when the panel is the home screen.": "Οι εφαρμογές αυτής της συσκευής, πάτα για να ανοίξει. Καλή πρώτη σελίδα όταν το πάνελ είναι η αρχική οθόνη."
    }
  },
  "vi": {
    "strings": {
      "phoneapps.needsApp": "Mở trang này trong ứng dụng PhoneBox để xem các ứng dụng của thiết bị",
      "phoneapps.updateApp": "Cập nhật ứng dụng PhoneBox trên thiết bị này để xem các ứng dụng của nó"
    },
    "catalog": {
      "Apps (this device)": "Ứng dụng (thiết bị này)",
      "Apps to show, by name or part of it, separated by commas (empty = all)": "Ứng dụng cần hiện, theo tên hoặc một phần tên, phân cách bằng dấu phẩy (để trống = tất cả)",
      "Launchable apps on this device, with search; tap one to open it. The list and icons come from the device and stay on it.": "Các ứng dụng có thể mở trên thiết bị này, có tìm kiếm; chạm vào một ứng dụng để mở. Danh sách và biểu tượng lấy từ thiết bị và ở lại trên thiết bị.",
      "Apps": "Ứng dụng",
      "Launchable apps on this device, tap to open. A good first page when the panel is the home screen.": "Các ứng dụng trên thiết bị này, chạm để mở. Một trang đầu tiên tốt khi bảng điều khiển là màn hình chính."
    }
  },
  "zh": {
    "strings": {
      "phoneapps.needsApp": "在 PhoneBox 应用中打开此页面，即可查看设备上的应用",
      "phoneapps.updateApp": "在此设备上更新 PhoneBox 应用，即可查看其应用"
    },
    "catalog": {
      "Apps (this device)": "应用（本设备）",
      "Apps to show, by name or part of it, separated by commas (empty = all)": "要显示的应用，按名称或名称的一部分，用逗号分隔（留空 = 全部）",
      "Launchable apps on this device, with search; tap one to open it. The list and icons come from the device and stay on it.": "此设备上可启动的应用，可搜索；点按即可打开。列表和图标来自设备，并且只保留在设备上。",
      "Apps": "应用",
      "Launchable apps on this device, tap to open. A good first page when the panel is the home screen.": "此设备上的应用，点按即可打开。当面板作为主屏幕时，适合作为第一页。"
    }
  },
  "ja": {
    "strings": {
      "phoneapps.needsApp": "デバイスのアプリを表示するには、このページを PhoneBox アプリで開いてください",
      "phoneapps.updateApp": "アプリを表示するには、このデバイスの PhoneBox アプリを更新してください"
    },
    "catalog": {
      "Apps (this device)": "アプリ（このデバイス）",
      "Apps to show, by name or part of it, separated by commas (empty = all)": "表示するアプリ（名前またはその一部、カンマ区切り。空欄 = すべて）",
      "Launchable apps on this device, with search; tap one to open it. The list and icons come from the device and stay on it.": "このデバイスで起動できるアプリ（検索付き）。タップすると開きます。一覧とアイコンはデバイスから取得し、デバイスの外には出ません。",
      "Apps": "アプリ",
      "Launchable apps on this device, tap to open. A good first page when the panel is the home screen.": "このデバイスのアプリ。タップで開きます。パネルをホーム画面にしているときの最初のページに最適です。"
    }
  },
  "ko": {
    "strings": {
      "phoneapps.needsApp": "기기의 앱을 보려면 PhoneBox 앱에서 이 페이지를 여세요",
      "phoneapps.updateApp": "앱을 보려면 이 기기의 PhoneBox 앱을 업데이트하세요"
    },
    "catalog": {
      "Apps (this device)": "앱 (이 기기)",
      "Apps to show, by name or part of it, separated by commas (empty = all)": "표시할 앱, 이름 또는 이름의 일부, 쉼표로 구분 (비우면 = 모두)",
      "Launchable apps on this device, with search; tap one to open it. The list and icons come from the device and stay on it.": "이 기기에서 실행할 수 있는 앱, 검색 가능; 탭하면 열립니다. 목록과 아이콘은 기기에서 가져오며 기기 밖으로 나가지 않습니다.",
      "Apps": "앱",
      "Launchable apps on this device, tap to open. A good first page when the panel is the home screen.": "이 기기의 앱, 탭하면 열립니다. 패널이 홈 화면일 때 첫 페이지로 좋습니다."
    }
  },
  "id": {
    "strings": {
      "phoneapps.needsApp": "Buka halaman ini di aplikasi PhoneBox untuk melihat aplikasi perangkat",
      "phoneapps.updateApp": "Perbarui aplikasi PhoneBox di perangkat ini untuk melihat aplikasinya"
    },
    "catalog": {
      "Apps (this device)": "Aplikasi (perangkat ini)",
      "Apps to show, by name or part of it, separated by commas (empty = all)": "Aplikasi yang ditampilkan, menurut nama atau sebagiannya, dipisahkan koma (kosong = semua)",
      "Launchable apps on this device, with search; tap one to open it. The list and icons come from the device and stay on it.": "Aplikasi yang bisa dibuka di perangkat ini, dengan pencarian; ketuk salah satu untuk membukanya. Daftar dan ikonnya berasal dari perangkat dan tetap di sana.",
      "Apps": "Aplikasi",
      "Launchable apps on this device, tap to open. A good first page when the panel is the home screen.": "Aplikasi di perangkat ini, ketuk untuk membuka. Halaman pertama yang bagus saat panel menjadi layar utama."
    }
  },
  "th": {
    "strings": {
      "phoneapps.needsApp": "เปิดหน้านี้ในแอป PhoneBox เพื่อดูแอปของอุปกรณ์",
      "phoneapps.updateApp": "อัปเดตแอป PhoneBox บนอุปกรณ์นี้เพื่อดูแอปของอุปกรณ์"
    },
    "catalog": {
      "Apps (this device)": "แอป (อุปกรณ์นี้)",
      "Apps to show, by name or part of it, separated by commas (empty = all)": "แอปที่จะแสดง ตามชื่อหรือบางส่วนของชื่อ คั่นด้วยจุลภาค (เว้นว่าง = ทั้งหมด)",
      "Launchable apps on this device, with search; tap one to open it. The list and icons come from the device and stay on it.": "แอปที่เปิดได้บนอุปกรณ์นี้ พร้อมการค้นหา แตะแอปเพื่อเปิด รายการและไอคอนมาจากอุปกรณ์และอยู่บนอุปกรณ์เท่านั้น",
      "Apps": "แอป",
      "Launchable apps on this device, tap to open. A good first page when the panel is the home screen.": "แอปบนอุปกรณ์นี้ แตะเพื่อเปิด เหมาะเป็นหน้าแรกเมื่อแผงเป็นหน้าจอหลัก"
    }
  },
  "uk": {
    "strings": {
      "phoneapps.needsApp": "Відкрийте цю сторінку в застосунку PhoneBox, щоб побачити застосунки пристрою",
      "phoneapps.updateApp": "Оновіть застосунок PhoneBox на цьому пристрої, щоб побачити його застосунки"
    },
    "catalog": {
      "Apps (this device)": "Застосунки (цей пристрій)",
      "Apps to show, by name or part of it, separated by commas (empty = all)": "Які застосунки показувати, за назвою або її частиною, через кому (порожньо = усі)",
      "Launchable apps on this device, with search; tap one to open it. The list and icons come from the device and stay on it.": "Застосунки цього пристрою, які можна запустити, з пошуком; торкніться одного, щоб відкрити. Список і значки беруться з пристрою і залишаються на ньому.",
      "Apps": "Застосунки",
      "Launchable apps on this device, tap to open. A good first page when the panel is the home screen.": "Застосунки цього пристрою, торкніться, щоб відкрити. Гарна перша сторінка, коли панель є головним екраном."
    }
  },
  "hi": {
    "strings": {
      "phoneapps.needsApp": "डिवाइस के ऐप देखने के लिए यह पेज PhoneBox ऐप में खोलें",
      "phoneapps.updateApp": "इसके ऐप देखने के लिए इस डिवाइस पर PhoneBox ऐप अपडेट करें"
    },
    "catalog": {
      "Apps (this device)": "ऐप (यह डिवाइस)",
      "Apps to show, by name or part of it, separated by commas (empty = all)": "दिखाने के लिए ऐप, नाम या उसके हिस्से से, अल्पविराम से अलग (खाली = सभी)",
      "Launchable apps on this device, with search; tap one to open it. The list and icons come from the device and stay on it.": "इस डिवाइस के खोले जा सकने वाले ऐप, खोज के साथ; किसी ऐप को खोलने के लिए उस पर टैप करें। सूची और आइकन डिवाइस से आते हैं और डिवाइस पर ही रहते हैं।",
      "Apps": "ऐप",
      "Launchable apps on this device, tap to open. A good first page when the panel is the home screen.": "इस डिवाइस के ऐप, खोलने के लिए टैप करें। जब पैनल होम स्क्रीन हो, तब यह एक अच्छा पहला पेज है।"
    }
  },
  "cs": {
    "strings": {
      "phoneapps.needsApp": "Otevřete tuto stránku v aplikaci PhoneBox, abyste viděli aplikace zařízení",
      "phoneapps.updateApp": "Aktualizujte aplikaci PhoneBox v tomto zařízení, abyste viděli jeho aplikace"
    },
    "catalog": {
      "Apps (this device)": "Aplikace (toto zařízení)",
      "Apps to show, by name or part of it, separated by commas (empty = all)": "Aplikace k zobrazení, podle názvu nebo jeho části, oddělené čárkami (prázdné = všechny)",
      "Launchable apps on this device, with search; tap one to open it. The list and icons come from the device and stay on it.": "Aplikace tohoto zařízení, které lze spustit, s vyhledáváním; klepnutím aplikaci otevřete. Seznam a ikony pocházejí ze zařízení a zůstávají v něm.",
      "Apps": "Aplikace",
      "Launchable apps on this device, tap to open. A good first page when the panel is the home screen.": "Aplikace tohoto zařízení, klepnutím otevřete. Dobrá první stránka, když je panel domovskou obrazovkou."
    }
  },
  "ar": {
    "strings": {
      "phoneapps.needsApp": "افتح هذه الصفحة في تطبيق PhoneBox لرؤية تطبيقات الجهاز",
      "phoneapps.updateApp": "حدّث تطبيق PhoneBox على هذا الجهاز لرؤية تطبيقاته"
    },
    "catalog": {
      "Apps (this device)": "التطبيقات (هذا الجهاز)",
      "Apps to show, by name or part of it, separated by commas (empty = all)": "التطبيقات المراد عرضها، بالاسم أو جزء منه، مفصولة بفواصل (فارغ = الكل)",
      "Launchable apps on this device, with search; tap one to open it. The list and icons come from the device and stay on it.": "التطبيقات التي يمكن تشغيلها على هذا الجهاز، مع البحث؛ المس أحدها لفتحه. القائمة والأيقونات تأتي من الجهاز وتبقى عليه.",
      "Apps": "التطبيقات",
      "Launchable apps on this device, tap to open. A good first page when the panel is the home screen.": "تطبيقات هذا الجهاز، المس للفتح. صفحة أولى جيدة عندما تكون اللوحة هي الشاشة الرئيسية."
    }
  },
  "zh-Hant": {
    "strings": {
      "phoneapps.needsApp": "在 PhoneBox 應用程式中開啟此頁面，即可查看裝置上的應用程式",
      "phoneapps.updateApp": "在此裝置上更新 PhoneBox 應用程式，即可查看它的應用程式"
    },
    "catalog": {
      "Apps (this device)": "應用程式（本裝置）",
      "Apps to show, by name or part of it, separated by commas (empty = all)": "要顯示的 App，依名稱或名稱的一部分，以逗號分隔（留空 = 全部）",
      "Launchable apps on this device, with search; tap one to open it. The list and icons come from the device and stay on it.": "此裝置上可啟動的應用程式，可搜尋；輕觸即可開啟。清單和圖示來自裝置，並且只保留在裝置上。",
      "Apps": "應用程式",
      "Launchable apps on this device, tap to open. A good first page when the panel is the home screen.": "此裝置上的應用程式，輕觸即可開啟。面板作為主畫面時，適合當作第一頁。"
    }
  }
}));
