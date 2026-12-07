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
      "Launchable apps on this device, with search; tap one to open it. The list and icons come from the device and stay on it.": "此裝置上可啟動的應用程式，可搜尋；輕觸即可開啟。清單和圖示來自裝置，並且只保留在裝置上。",
      "Apps": "應用程式",
      "Launchable apps on this device, tap to open. A good first page when the panel is the home screen.": "此裝置上的應用程式，輕觸即可開啟。面板作為主畫面時，適合當作第一頁。"
    }
  }
}));
