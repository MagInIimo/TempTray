using System;
using System.Collections.Generic;
using System.Globalization;

namespace TempTray
{
    public static class Loc
    {
        private static readonly string[] Languages = { "en", "ru", "uk", "es", "pt-br", "de", "fr" };
        private static string _mode = "auto";
        private static volatile string _language = DetectSystemLanguage();
        public static string Mode { get { return _mode; } }
        public static string LanguageCode { get { return _language; } }
        public static bool IsRu { get { return _language == "ru"; } }
        public static string[] SupportedLanguages { get { return (string[])Languages.Clone(); } }

        public static string GetLanguageName(string code)
        {
            switch (NormalizeMode(code))
            {
                case "en": return "English";
                case "ru": return "Русский";
                case "uk": return "Українська";
                case "es": return "Español";
                case "pt-br": return "Português (Brasil)";
                case "de": return "Deutsch";
                case "fr": return "Français";
                default: return T("Авто (Windows)", "Auto (Windows)");
            }
        }

        public static string NormalizeMode(string mode)
        {
            string m = (mode ?? "auto").Trim().ToLowerInvariant();
            if (m == "pt") m = "pt-br";
            return Array.IndexOf(Languages, m) >= 0 ? m : "auto";
        }

        public static void SetLanguage(string mode)
        {
            _mode = NormalizeMode(mode);
            _language = _mode == "auto" ? DetectSystemLanguage() : _mode;
        }

        private static string DetectSystemLanguage()
        {
            try
            {
                string iso = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
                if (iso == "pt") return "pt-br";
                return Array.IndexOf(Languages, iso) >= 0 ? iso : "en";
            }
            catch { return "en"; }
        }

        public static string T(string ru, string en)
        {
            string lang = _language;
            if (lang == "ru") return ru;
            int index = lang == "uk" ? 0 : lang == "es" ? 1 : lang == "pt-br" ? 2 : lang == "de" ? 3 : lang == "fr" ? 4 : -1;
            string[] translated;
            return index >= 0 && en != null && Catalog.TryGetValue(en, out translated) ? translated[index] : en;
        }

        public static string T(string ru, string en, string uk)
        {
            return _language == "uk" ? uk : T(ru, en);
        }

        // Sensor diagnostics are stored in their original invariant form for logic and
        // localized only for display so switching UI languages does not change detection.
        public static string SensorDiagnostic(string value)
        {
            if (string.IsNullOrEmpty(value)) return value;
            if (value == "PawnIOLib.dll не найден") return T("PawnIOLib.dll не найден", "PawnIOLib.dll not found");
            if (value == "Несовместимая версия PawnIOLib.dll") return T("Несовместимая версия PawnIOLib.dll", "Incompatible PawnIOLib.dll version");
            if (value == "Нужны права администратора") return T("Нужны права администратора", "Administrator rights required");
            if (value == "nvml.dll не найден") return T("nvml.dll не найден", "nvml.dll not found");
            const string loadPrefix = "Не удалось загрузить PawnIOLib.dll (код ";
            if (value.StartsWith(loadPrefix, StringComparison.Ordinal)) return T("Не удалось загрузить PawnIOLib.dll (код ", "Could not load PawnIOLib.dll (code ") + value.Substring(loadPrefix.Length);
            const string missingPrefix = "Не найден ";
            if (value.StartsWith(missingPrefix, StringComparison.Ordinal)) return T("Не найден ", "Not found: ") + value.Substring(missingPrefix.Length);
            const string family = "AMD Family ";
            if (value.StartsWith(family, StringComparison.Ordinal))
            {
                const string unsupported = " не поддерживается", notYet = " пока не поддерживается";
                if (value.EndsWith(notYet, StringComparison.Ordinal)) return string.Format(T("AMD Family {0} пока не поддерживается", "AMD Family {0} not supported yet"), value.Substring(family.Length, value.Length - family.Length - notYet.Length));
                if (value.EndsWith(unsupported, StringComparison.Ordinal)) return string.Format(T("AMD Family {0} не поддерживается", "AMD Family {0} not supported"), value.Substring(family.Length, value.Length - family.Length - unsupported.Length));
            }
            return value; // Native HRESULTs and foreign exception messages are kept intact.
        }

        // English source keys. Columns: Ukrainian, Spanish, Brazilian Portuguese, German, French.
        private static readonly Dictionary<string, string[]> Catalog = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            { "1 row", new string[] { "1 рядок", "1 fila", "1 linha", "1 Zeile", "1 ligne" } },
            { "1 second", new string[] { "1 секунда", "1 segundo", "1 segundo", "1 Sekunde", "1 seconde" } },
            { "2 rows", new string[] { "2 рядки", "2 filas", "2 linhas", "2 Zeilen", "2 lignes" } },
            { "2 seconds", new string[] { "2 секунди", "2 segundos", "2 segundos", "2 Sekunden", "2 secondes" } },
            { "5 seconds", new string[] { "5 секунд", "5 segundos", "5 segundos", "5 Sekunden", "5 secondes" } },
            { "Auto (Windows)", new string[] { "Авто (як у Windows)", "Automático (Windows)", "Automático (Windows)", "Automatisch (Windows)", "Automatique (Windows)" } },
            { "Autostart", new string[] { "Автозапуск", "Inicio automático", "Início automático", "Autostart", "Démarrage auto." } },
            { "Background", new string[] { "Тло", "Fondo", "Fundo", "Hintergrund", "Arrière-plan" } },
            { "COLOR", new string[] { "КОЛІР", "COLOR", "COR", "FARBE", "COULEUR" } },
            { "Cancel", new string[] { "Скасувати", "Cancelar", "Cancelar", "Abbrechen", "Annuler" } },
            { "Clear", new string[] { "Очистити", "Borrar", "Limpar", "Leeren", "Effacer" } },
            { "Compact", new string[] { "Компактний", "Compacto", "Compacto", "Kompakt", "Compact" } },
            { "Configuring autostart…", new string[] { "Налаштовую автозапуск…", "Configurando inicio automático…", "Configurando início automático…", "Autostart wird eingerichtet…", "Configuration du démarrage…" } },
            { "Copied ✓", new string[] { "Скопійовано ✓", "Copiado ✓", "Copiado ✓", "Kopiert ✓", "Copié ✓" } },
            { "Copy", new string[] { "Копіювати", "Copiar", "Copiar", "Kopieren", "Copier" } },
            { "Creating Start Menu shortcut & uninstall entry…", new string[] { "Створюю ярлик у меню «Пуск» і запис для видалення…", "Creando acceso directo y opción de desinstalación…", "Criando atalho e opção de desinstalação…", "Startmenü-Verknüpfung und Deinstallationseintrag werden erstellt…", "Création du raccourci et de l’entrée de désinstallation…" } },
            { "Custom", new string[] { "Власний", "Personalizado", "Personalizado", "Benutzerdefiniert", "Personnalisé" } },
            { "Custom color…", new string[] { "Власний колір…", "Color personalizado…", "Cor personalizada…", "Eigene Farbe…", "Couleur personnalisée…" } },
            { "Customize pill background, color, opacity and border", new string[] { "Налаштувати тло, колір, непрозорість і рамку віджета", "Personalizar fondo, color, opacidad y borde del indicador", "Personalizar fundo, cor, opacidade e borda", "Hintergrund, Farbe, Deckkraft und Rahmen anpassen", "Personnaliser fond, couleur, opacité et bordure" } },
            { "Dark", new string[] { "Темний", "Oscuro", "Escuro", "Dunkel", "Sombre" } },
            { "Default (4 px)", new string[] { "Типово (4 пкс)", "Predeterminado (4 px)", "Padrão (4 px)", "Standard (4 px)", "Par défaut (4 px)" } },
            { "Exit", new string[] { "Вийти", "Salir", "Sair", "Beenden", "Quitter" } },
            { "Glass", new string[] { "Скло", "Cristal", "Vidro", "Glas", "Verre" } },
            { "Hide in fullscreen", new string[] { "Приховувати в повноекранному режимі", "Ocultar en pantalla completa", "Ocultar em tela cheia", "Im Vollbild ausblenden", "Masquer en plein écran" } },
            { "Install", new string[] { "Встановити", "Instalar", "Instalar", "Installieren", "Installer" } },
            { "Language", new string[] { "Мова", "Idioma", "Idioma", "Sprache", "Langue" } },
            { "Launch at startup", new string[] { "Запускати автоматично", "Iniciar al arrancar", "Iniciar automaticamente", "Beim Start ausführen", "Lancer au démarrage" } },
            { "Layout", new string[] { "Компонування", "Diseño", "Layout", "Layout", "Disposition" } },
            { "Light", new string[] { "Світлий", "Claro", "Claro", "Hell", "Clair" } },
            { "Mini", new string[] { "Міні", "Mini", "Mini", "Mini", "Mini" } },
            { "Move left (+6 px)", new string[] { "Зсунути ліворуч (+6 пкс)", "Mover a la izquierda (+6 px)", "Mover para esquerda (+6 px)", "Nach links (+6 px)", "Déplacer à gauche (+6 px)" } },
            { "Move right (-6 px)", new string[] { "Зсунути праворуч (−6 пкс)", "Mover a la derecha (-6 px)", "Mover para direita (-6 px)", "Nach rechts (-6 px)", "Déplacer à droite (-6 px)" } },
            { "Opacity", new string[] { "Непрозорість", "Opacidad", "Opacidade", "Deckkraft", "Opacité" } },
            { "Open panel", new string[] { "Відкрити панель", "Abrir panel", "Abrir painel", "Panel öffnen", "Ouvrir le panneau" } },
            { "Preparing…", new string[] { "Підготовка…", "Preparando…", "Preparando…", "Vorbereitung…", "Préparation…" } },
            { "Refresh interval", new string[] { "Інтервал оновлення", "Intervalo de actualización", "Intervalo de atualização", "Aktualisierungsintervall", "Intervalle d’actualisation" } },
            { "Save", new string[] { "Зберегти", "Guardar", "Salvar", "Speichern", "Enregistrer" } },
            { "Single row", new string[] { "Один рядок", "Una fila", "Uma linha", "Eine Zeile", "Une ligne" } },
            { "Stopping previous version…", new string[] { "Зупиняю попередню версію…", "Cerrando versión anterior…", "Encerrando versão anterior…", "Vorherige Version wird beendet…", "Arrêt de la version précédente…" } },
            { "Subtle pill (default)", new string[] { "Ненав’язливий віджет (типово)", "Indicador discreto (predeterminado)", "Indicador discreto (padrão)", "Dezente Anzeige (Standard)", "Indicateur discret (par défaut)" } },
            { "Support project", new string[] { "Підтримати проєкт", "Apoyar proyecto", "Apoiar projeto", "Projekt unterstützen", "Soutenir le projet" } },
            { "Thin border", new string[] { "Тонка рамка", "Borde fino", "Borda fina", "Dünner Rahmen", "Bordure fine" } },
            { "Transparent (match taskbar)", new string[] { "Прозорий (як панель завдань)", "Transparente (barra de tareas)", "Transparente (barra de tarefas)", "Transparent (wie Taskleiste)", "Transparent (barre des tâches)" } },
            { "Tray offset (", new string[] { "Зсув у треї (", "Desplazamiento (", "Deslocamento (", "Tray-Abstand (", "Décalage (" } },
            { "Two rows", new string[] { "Два рядки", "Dos filas", "Duas linhas", "Zwei Zeilen", "Deux lignes" } },
            { "Uninstall", new string[] { "Видалити", "Desinstalar", "Desinstalar", "Deinstallieren", "Désinstaller" } },
            { "Widget background", new string[] { "Тло віджета", "Fondo del widget", "Fundo do widget", "Widget-Hintergrund", "Fond du widget" } },
            { "s", new string[] { "с", "s", "s", "s", "s" } },
            { "Administrator", new string[] { "Адміністратор", "Administrador", "Administrador", "Administrator", "Administrateur" } },
            { "Administrator rights are required for CPU temperature (PawnIO).", new string[] { "Для температури CPU потрібні права адміністратора (PawnIO).", "Se requieren permisos de administrador para la temperatura de CPU (PawnIO).", "São necessários privilégios de administrador para a temperatura da CPU (PawnIO).", "Für die CPU-Temperatur sind Administratorrechte nötig (PawnIO).", "Les droits administrateur sont nécessaires pour la température CPU (PawnIO)." } },
            { "CHIPLETS (CCD)", new string[] { "ЧІПЛЕТИ (CCD)", "CHIPLETS (CCD)", "CHIPLETS (CCD)", "CHIPLETS (CCD)", "CHIPLETS (CCD)" } },
            { "CORES", new string[] { "ЯДРА", "NÚCLEOS", "NÚCLEOS", "KERNE", "CŒURS" } },
            { "Checking PawnIO sensor driver…", new string[] { "Перевірка драйвера датчиків PawnIO…", "Comprobando controlador PawnIO…", "Verificando driver PawnIO…", "PawnIO-Sensortreiber wird geprüft…", "Vérification du pilote PawnIO…" } },
            { "Copying to Program Files…", new string[] { "Копіювання до Program Files…", "Copiando en Program Files…", "Copiando para Program Files…", "Kopieren nach Program Files…", "Copie dans Program Files…" } },
            { "Downloading PawnIO from GitHub…", new string[] { "Завантаження PawnIO з GitHub…", "Descargando PawnIO de GitHub…", "Baixando PawnIO do GitHub…", "PawnIO wird von GitHub geladen…", "Téléchargement de PawnIO depuis GitHub…" } },
            { "Downloading and installing update…", new string[] { "Завантаження та встановлення оновлення…", "Descargando e instalando actualización…", "Baixando e instalando atualização…", "Update wird geladen und installiert…", "Téléchargement et installation de la mise à jour…" } },
            { "Enable", new string[] { "Увімкнути", "Activar", "Ativar", "Aktivieren", "Activer" } },
            { "Failed to complete TempTray setup:\n\n", new string[] { "Не вдалося завершити встановлення TempTray:\n\n", "No se completó la instalación de TempTray:\n\n", "Falha ao instalar o TempTray:\n\n", "TempTray-Installation fehlgeschlagen:\n\n", "Échec de l’installation de TempTray :\n\n" } },
            { "Fan", new string[] { "Вентилятор", "Ventilador", "Ventoinha", "Lüfter", "Ventilateur" } },
            { "GB", new string[] { "ГБ", "GB", "GB", "GB", "Go" } },
            { "GHz", new string[] { "ГГц", "GHz", "GHz", "GHz", "GHz" } },
            { "GPU only", new string[] { "Лише GPU", "Solo GPU", "Só GPU", "Nur GPU", "GPU uniquement" } },
            { "GRAPHICS", new string[] { "ГРАФІКА", "GRÁFICOS", "GRÁFICOS", "GRAFIK", "GRAPHIQUES" } },
            { "If you find TempTray useful, thanks for supporting development!", new string[] { "Якщо TempTray вам корисний, дякуємо за підтримку розробки!", "Si TempTray te resulta útil, ¡gracias por apoyar su desarrollo!", "Se o TempTray for útil, obrigado por apoiar o desenvolvimento!", "Wenn dir TempTray hilft, danke für deine Unterstützung!", "Si TempTray vous est utile, merci de soutenir son développement !" } },
            { "Install official PawnIO driver (pawnio.eu) for CPU temps", new string[] { "Встановити офіційний драйвер PawnIO (pawnio.eu) для температури CPU", "Instalar controlador oficial PawnIO (pawnio.eu) para temperaturas de CPU", "Instalar driver oficial PawnIO (pawnio.eu) para temperaturas da CPU", "Offiziellen PawnIO-Treiber (pawnio.eu) für CPU-Temperaturen installieren", "Installer le pilote PawnIO officiel (pawnio.eu) pour les températures CPU" } },
            { "Installing PawnIO driver…", new string[] { "Встановлення драйвера PawnIO…", "Instalando controlador PawnIO…", "Instalando driver PawnIO…", "PawnIO-Treiber wird installiert…", "Installation du pilote PawnIO…" } },
            { "Installing PawnIO via winget…", new string[] { "Встановлення PawnIO через winget…", "Instalando PawnIO mediante winget…", "Instalando PawnIO via winget…", "PawnIO wird über winget installiert…", "Installation de PawnIO via winget…" } },
            { "Installs to C:\\Program Files\\TempTray\\, adds a Start Menu shortcut and Apps & Features entry. You can safely delete the downloaded file afterwards.", new string[] { "Встановлюється до C:\\Program Files\\TempTray\\, додає ярлик у меню «Пуск» і запис у списку програм. Завантажений файл після цього можна видалити.", "Instala en C:\\Program Files\\TempTray\\ y añade un acceso directo en Inicio y una entrada en aplicaciones instaladas. Después puedes eliminar el archivo descargado.", "Instala em C:\\Program Files\\TempTray\\, cria atalho no menu Iniciar e entrada em aplicativos instalados. Depois é seguro excluir o arquivo baixado.", "Installiert nach C:\\Program Files\\TempTray\\, erstellt einen Startmenü-Eintrag und einen Eintrag unter installierten Apps. Die heruntergeladene Datei kann danach gelöscht werden.", "Installation dans C:\\Program Files\\TempTray\\, avec raccourci dans Démarrer et entrée dans les applications installées. Le fichier téléchargé peut ensuite être supprimé." } },
            { "LOAD (%)", new string[] { "НАВАНТАЖЕННЯ (%)", "CARGA (%)", "CARGA (%)", "AUSLASTUNG (%)", "CHARGE (%)" } },
            { "Launch at Windows login (Task Scheduler)", new string[] { "Запуск при вході до Windows (планувальник завдань)", "Iniciar al entrar en Windows (programador de tareas)", "Iniciar ao entrar no Windows (Agendador de Tarefas)", "Bei Windows-Anmeldung starten (Aufgabenplanung)", "Lancer à la connexion Windows (planificateur de tâches)" } },
            { "Load", new string[] { "Навантаження", "Carga", "Carga", "Auslastung", "Charge" } },
            { "MHz", new string[] { "МГц", "MHz", "MHz", "MHz", "MHz" } },
            { "No", new string[] { "Ні", "No", "Não", "Nein", "Non" } },
            { "No sensors", new string[] { "Немає датчиків", "Sin sensores", "Sem sensores", "Keine Sensoren", "Aucun capteur" } },
            { "Open source: github.com/MagInIimo/TempTray", new string[] { "Відкритий код: github.com/MagInIimo/TempTray", "Código abierto: github.com/MagInIimo/TempTray", "Código aberto: github.com/MagInIimo/TempTray", "Open Source: github.com/MagInIimo/TempTray", "Code ouvert : github.com/MagInIimo/TempTray" } },
            { "PC Temperatures", new string[] { "Температури ПК", "Temperaturas del PC", "Temperaturas do PC", "PC-Temperaturen", "Températures du PC" } },
            { "PROCESSOR", new string[] { "ПРОЦЕСОР", "PROCESADOR", "PROCESSADOR", "PROZESSOR", "PROCESSEUR" } },
            { "PawnIO sensor driver is missing — CPU temperature is unavailable without it.", new string[] { "Драйвер датчиків PawnIO відсутній — без нього температура CPU недоступна.", "Falta el controlador PawnIO; sin él no está disponible la temperatura de CPU.", "Driver PawnIO ausente; sem ele a temperatura da CPU não está disponível.", "PawnIO-Sensortreiber fehlt – CPU-Temperatur ohne ihn nicht verfügbar.", "Pilote PawnIO absent — température CPU indisponible sans lui." } },
            { "Reset Min/Max", new string[] { "Скинути мін/макс", "Reiniciar mín/máx", "Redefinir mín/máx", "Min/Max zurücksetzen", "Réinitialiser min/max" } },
            { "Reset min/max", new string[] { "Скинути мін/макс", "Reiniciar mín/máx", "Redefinir mín/máx", "Min/Max zurücksetzen", "Réinitialiser min/max" } },
            { "Restart as Administrator", new string[] { "Перезапустити від адміністратора", "Reiniciar como administrador", "Reiniciar como administrador", "Als Administrator neu starten", "Redémarrer en administrateur" } },
            { "Show labels (CPU/GPU)", new string[] { "Показувати підписи (CPU/GPU)", "Mostrar etiquetas (CPU/GPU)", "Mostrar rótulos (CPU/GPU)", "Beschriftungen anzeigen (CPU/GPU)", "Afficher les libellés (CPU/GPU)" } },
            { "Starting TempTray…", new string[] { "Запуск TempTray…", "Iniciando TempTray…", "Iniciando TempTray…", "TempTray startet…", "Démarrage de TempTray…" } },
            { "Style", new string[] { "Стиль", "Estilo", "Estilo", "Stil", "Style" } },
            { "Support TempTray", new string[] { "Підтримати TempTray", "Apoyar TempTray", "Apoiar TempTray", "TempTray unterstützen", "Soutenir TempTray" } },
            { "TEMP (°C)", new string[] { "ТЕМП. (°C)", "TEMP (°C)", "TEMP (°C)", "TEMP. (°C)", "TEMP. (°C)" } },
            { "TempTray Setup", new string[] { "Встановлення TempTray", "Instalación de TempTray", "Instalação do TempTray", "TempTray-Installation", "Installation de TempTray" } },
            { "TempTray is installed and already shows GPU temperature.\n\nPlease reboot once to activate the PawnIO driver for CPU temperatures.", new string[] { "TempTray встановлено, температура GPU вже відображається.\n\nПерезавантажте ПК, щоб активувати драйвер PawnIO для температур процесора.", "TempTray está instalado y ya muestra la temperatura de GPU.\n\nReinicia el PC para activar el controlador PawnIO de temperaturas de CPU.", "O TempTray está instalado e já mostra a temperatura da GPU.\n\nReinicie o PC para ativar o driver PawnIO de temperaturas da CPU.", "TempTray ist installiert und zeigt bereits die GPU-Temperatur.\n\nBitte den PC neu starten, um den PawnIO-Treiber für CPU-Temperaturen zu aktivieren.", "TempTray est installé et affiche déjà la température GPU.\n\nRedémarrez le PC pour activer le pilote PawnIO pour les températures CPU." } },
            { "TempTray is installed, but the PawnIO driver could not be installed automatically.\n\nWithout PawnIO only GPU temperature is shown. Open pawnio.eu to install it manually?", new string[] { "TempTray встановлено, але драйвер PawnIO не вдалося встановити автоматично.\n\nБез нього відображається лише температура GPU. Відкрити pawnio.eu для ручного встановлення?", "TempTray está instalado, pero no se pudo instalar PawnIO automáticamente.\n\nSin PawnIO solo se muestra la temperatura de GPU. ¿Abrir pawnio.eu para instalarlo manualmente?", "O TempTray está instalado, mas o PawnIO não pôde ser instalado automaticamente.\n\nSem PawnIO só é exibida a temperatura da GPU. Abrir pawnio.eu para instalar manualmente?", "TempTray ist installiert, aber PawnIO konnte nicht automatisch installiert werden.\n\nOhne PawnIO wird nur die GPU-Temperatur angezeigt. pawnio.eu zur manuellen Installation öffnen?", "TempTray est installé, mais PawnIO n’a pas pu être installé automatiquement.\n\nSans PawnIO, seule la température GPU est affichée. Ouvrir pawnio.eu pour l’installer manuellement ?" } },
            { "TempTray v1.0.8 Setup", new string[] { "Встановлення TempTray v1.0.8", "Instalación de TempTray v1.0.8", "Instalação do TempTray v1.0.8", "TempTray v1.0.8 installieren", "Installer TempTray v1.0.8" } },
            { "TempTray will be removed from Program Files, Start Menu, Installed apps, and startup.\n\nThe shared PawnIO driver will remain installed for other apps.", new string[] { "TempTray буде видалено з Program Files, меню «Пуск», списку програм і автозапуску.\n\nСпільний драйвер PawnIO залишиться для інших застосунків.", "TempTray se eliminará de Program Files, menú Inicio, aplicaciones instaladas e inicio automático.\n\nEl controlador PawnIO compartido se conservará para otras aplicaciones.", "O TempTray será removido de Program Files, menu Iniciar, aplicativos instalados e inicialização automática.\n\nO driver PawnIO compartilhado ficará instalado para outros apps.", "TempTray wird aus Program Files, Startmenü, installierten Apps und Autostart entfernt.\n\nDer gemeinsame PawnIO-Treiber bleibt für andere Apps installiert.", "TempTray sera supprimé de Program Files, du menu Démarrer, des applications installées et du démarrage.\n\nLe pilote partagé PawnIO restera installé pour les autres applications." } },
            { "TempTray — Setup", new string[] { "TempTray — Встановлення", "TempTray — Instalación", "TempTray — Instalação", "TempTray — Installation", "TempTray — Installation" } },
            { "TempTray — Temperature Monitor", new string[] { "TempTray — Монітор температур", "TempTray — Monitor de temperaturas", "TempTray — Monitor de temperaturas", "TempTray — Temperaturmonitor", "TempTray — Moniteur de température" } },
            { "Uninstall TempTray", new string[] { "Видалити TempTray", "Desinstalar TempTray", "Desinstalar TempTray", "TempTray deinstallieren", "Désinstaller TempTray" } },
            { "Uninstall TempTray?", new string[] { "Видалити TempTray?", "¿Desinstalar TempTray?", "Desinstalar TempTray?", "TempTray deinstallieren?", "Désinstaller TempTray ?" } },
            { "W", new string[] { "Вт", "W", "W", "W", "W" } },
            { "Yes", new string[] { "Так", "Sí", "Sim", "Ja", "Oui" } },
            { "load", new string[] { "навантаження", "carga", "carga", "Auslastung", "charge" } },
            { "max", new string[] { "макс.", "máx.", "máx.", "Max.", "max." } },
            { "min", new string[] { "мін.", "mín.", "mín.", "Min.", "min." } },
            { "no data", new string[] { "немає даних", "sin datos", "sem dados", "keine Daten", "aucune donnée" } },
            { "Panel image", new string[] { "Зображення панелі", "Imagen del panel", "Imagem do painel", "Panelbild", "Image du panneau" } },
            { "Choose image…", new string[] { "Вибрати зображення…", "Elegir imagen…", "Escolher imagem…", "Bild auswählen…", "Choisir une image…" } },
            { "Reset image", new string[] { "Скинути зображення", "Restablecer imagen", "Redefinir imagem", "Bild zurücksetzen", "Réinitialiser l’image" } },
            { "Images", new string[] { "Зображення", "Imágenes", "Imagens", "Bilder", "Images" } },
            { "Could not save the image. Choose a local PNG, JPEG or supported WebP up to 16 MB and 4096 × 4096 pixels.", new string[] { "Не вдалося зберегти зображення. Виберіть локальний PNG, JPEG або підтримуваний WebP до 16 МБ і 4096 × 4096 пікселів.", "No se pudo guardar la imagen. Elige un PNG, JPEG o WebP compatible local de hasta 16 MB y 4096 × 4096 píxeles.", "Não foi possível salvar a imagem. Escolha um PNG, JPEG ou WebP compatível local de até 16 MB e 4096 × 4096 pixels.", "Bild konnte nicht gespeichert werden. Wähle eine lokale PNG-, JPEG- oder unterstützte WebP-Datei bis 16 MB und 4096 × 4096 Pixel.", "Impossible d’enregistrer l’image. Choisissez un PNG, JPEG ou WebP compatible local de 16 Mo et 4096 × 4096 pixels maximum." } },
            { "Could not reset the image.", new string[] { "Не вдалося скинути зображення.", "No se pudo restablecer la imagen.", "Não foi possível redefinir a imagem.", "Bild konnte nicht zurückgesetzt werden.", "Impossible de réinitialiser l’image." } },
            { "Overview", new string[] { "Огляд", "Resumen", "Visão geral", "Übersicht", "Vue d’ensemble" } },
            { "Charts", new string[] { "Графіки", "Gráficos", "Gráficos", "Diagramme", "Graphiques" } },
            { "Temperature & load", new string[] { "Температура й навантаження", "Temperatura y carga", "Temperatura e carga", "Temperatur und Auslastung", "Température et charge" } },
            { "Choose image", new string[] { "Вибрати зображення", "Elegir imagen", "Escolher imagem", "Bild auswählen", "Choisir une image" } },
            { "Local sensor history", new string[] { "Локальна історія датчиків", "Historial local de sensores", "Histórico local de sensores", "Lokaler Sensorverlauf", "Historique local des capteurs" } },
            { "CPU history", new string[] { "Історія CPU", "Historial de CPU", "Histórico da CPU", "CPU-Verlauf", "Historique CPU" } },
            { "GPU history", new string[] { "Історія GPU", "Historial de GPU", "Histórico da GPU", "GPU-Verlauf", "Historique GPU" } },
            { "CPU", new string[] { "CPU", "CPU", "CPU", "CPU", "CPU" } },
            { "GPU", new string[] { "GPU", "GPU", "GPU", "GPU", "GPU" } },
            { "↑ Update", new string[] { "↑ Оновити", "↑ Actualizar", "↑ Atualizar", "↑ Update", "↑ Mise à jour" } },
            { "Update available: ", new string[] { "Доступне оновлення: ", "Actualización disponible: ", "Atualização disponível: ", "Update verfügbar: ", "Mise à jour disponible : " } },
            { "GPU sensor not found", new string[] { "Датчик GPU не знайдено", "Sensor de GPU no encontrado", "Sensor da GPU não encontrado", "GPU-Sensor nicht gefunden", "Capteur GPU introuvable" } },
            { "Could not read AMD SMN sensor", new string[] { "Не вдалося прочитати датчик AMD SMN", "No se pudo leer el sensor AMD SMN", "Não foi possível ler o sensor AMD SMN", "AMD-SMN-Sensor konnte nicht gelesen werden", "Impossible de lire le capteur AMD SMN" } },
            { "Could not read DTS sensor", new string[] { "Не вдалося прочитати датчик DTS", "No se pudo leer el sensor DTS", "Não foi possível ler o sensor DTS", "DTS-Sensor konnte nicht gelesen werden", "Impossible de lire le capteur DTS" } },
            { "Administrator rights required", new string[] { "Потрібні права адміністратора", "Se requieren permisos de administrador", "São necessários privilégios de administrador", "Administratorrechte erforderlich", "Droits administrateur requis" } },
            { "Live", new string[] { "Наживо", "En vivo", "Ao vivo", "Live", "En direct" } },
            { "PawnIO • Live", new string[] { "PawnIO • Наживо", "PawnIO • En vivo", "PawnIO • Ao vivo", "PawnIO • Live", "PawnIO • En direct" } },
            { "NVML • Live", new string[] { "NVML • Наживо", "NVML • En vivo", "NVML • Ao vivo", "NVML • Live", "NVML • En direct" } },
            { " (error)", new string[] { " (помилка)", " (error)", " (erro)", " (Fehler)", " (erreur)" } },
            { "ADL2 • Live", new string[] { "ADL2 • Наживо", "ADL2 • En vivo", "ADL2 • Ao vivo", "ADL2 • Live", "ADL2 • En direct" } },
            { "AMD F10 read error: 0x{0:X8}", new string[] { "Помилка читання AMD F10: 0x{0:X8}", "Error de lectura AMD F10: 0x{0:X8}", "Erro de leitura AMD F10: 0x{0:X8}", "AMD-F10-Lesefehler: 0x{0:X8}", "Erreur de lecture AMD F10 : 0x{0:X8}" } },
            { "AMD Family {0} not supported", new string[] { "AMD Family {0} не підтримується", "AMD Family {0} no compatible", "AMD Family {0} não suportada", "AMD Family {0} nicht unterstützt", "AMD Family {0} non prise en charge" } },
            { "AMD Family {0} not supported yet", new string[] { "AMD Family {0} ще не підтримується", "AMD Family {0} aún no compatible", "AMD Family {0} ainda não suportada", "AMD Family {0} noch nicht unterstützt", "AMD Family {0} pas encore prise en charge" } },
            { "Could not load PawnIOLib.dll (code ", new string[] { "Не вдалося завантажити PawnIOLib.dll (код ", "No se pudo cargar PawnIOLib.dll (código ", "Não foi possível carregar PawnIOLib.dll (código ", "PawnIOLib.dll konnte nicht geladen werden (Code ", "Impossible de charger PawnIOLib.dll (code " } },
            { "IGCL • Live", new string[] { "IGCL • Наживо", "IGCL • En vivo", "IGCL • Ao vivo", "IGCL • Live", "IGCL • En direct" } },
            { "Incompatible PawnIOLib.dll version", new string[] { "Несумісна версія PawnIOLib.dll", "Versión de PawnIOLib.dll incompatible", "Versão incompatível de PawnIOLib.dll", "Inkompatible PawnIOLib.dll-Version", "Version de PawnIOLib.dll incompatible" } },
            { "NVML temperature error: ", new string[] { "Помилка температури NVML: ", "Error de temperatura NVML: ", "Erro de temperatura NVML: ", "NVML-Temperaturfehler: ", "Erreur de température NVML : " } },
            { "Not found: ", new string[] { "Не знайдено: ", "No encontrado: ", "Não encontrado: ", "Nicht gefunden: ", "Introuvable : " } },
            { "PawnIOLib.dll not found", new string[] { "PawnIOLib.dll не знайдено", "PawnIOLib.dll no encontrado", "PawnIOLib.dll não encontrado", "PawnIOLib.dll nicht gefunden", "PawnIOLib.dll introuvable" } },
            { "nvml.dll not found", new string[] { "nvml.dll не знайдено", "nvml.dll no encontrado", "nvml.dll não encontrado", "nvml.dll nicht gefunden", "nvml.dll introuvable" } },
            { "TempTray v{0} Setup", new string[] { "Встановлення TempTray v{0}", "Instalación de TempTray v{0}", "Instalação do TempTray v{0}", "TempTray v{0} installieren", "Installer TempTray v{0}" } },
            { "New version {0} available — click to download and install automatically", new string[] { "Доступна нова версія {0} — натисніть, щоб завантажити й установити автоматично", "Nueva versión {0} disponible; clic para descargar e instalar", "Nova versão {0} disponível; clique para baixar e instalar", "Neue Version {0} verfügbar – klicken zum Herunterladen und Installieren", "Version {0} disponible — cliquer pour télécharger et installer" } },
            { "Could not prepare a safe update. The current version will remain running.", new string[] { "Не вдалося підготувати безпечне оновлення. Поточна версія продовжить працювати.", "No se pudo preparar una actualización segura. La versión actual seguirá funcionando.", "Não foi possível preparar uma atualização segura. A versão atual continuará funcionando.", "Sicheres Update konnte nicht vorbereitet werden. Die aktuelle Version läuft weiter.", "Impossible de préparer une mise à jour sûre. La version actuelle continuera de fonctionner." } },
            { "Memory clock", new string[] { "Частота пам’яті", "Frecuencia de memoria", "Frequência da memória", "Speichertakt", "Fréquence mémoire" } },
            { "Memory load", new string[] { "Навантаження пам’яті", "Carga de memoria", "Carga da memória", "Speicherauslastung", "Charge mémoire" } },
            { "TempTray {0}: SHA-256 matches the official GitHub release, but the publisher signature is not independently verified.\n\nInstalling will run the new file with administrator privileges.\nSHA-256: {1}\n\nInstall this update?", new string[] { "TempTray {0}: SHA-256 збігається з офіційним релізом GitHub, але підпис видавця не перевірено незалежно.\n\nПід час встановлення новий файл запуститься з правами адміністратора.\nSHA-256: {1}\n\nВстановити це оновлення?", "TempTray {0}: SHA-256 coincide con la versión oficial de GitHub, pero la firma del editor no se ha verificado de forma independiente.\n\nLa instalación ejecutará el nuevo archivo con privilegios de administrador.\nSHA-256: {1}\n\n¿Instalar esta actualización?", "TempTray {0}: SHA-256 coincide com o lançamento oficial do GitHub, mas a assinatura do editor não foi verificada de forma independente.\n\nA instalação executará o novo arquivo com privilégios de administrador.\nSHA-256: {1}\n\nInstalar esta atualização?", "TempTray {0}: SHA-256 stimmt mit dem offiziellen GitHub-Release überein, aber die Herausgebersignatur wurde nicht unabhängig geprüft.\n\nBei der Installation wird die neue Datei mit Administratorrechten ausgeführt.\nSHA-256: {1}\n\nDieses Update installieren?", "TempTray {0} : SHA-256 correspond à la version officielle de GitHub, mais la signature de l’éditeur n’a pas été vérifiée indépendamment.\n\nL’installation exécutera le nouveau fichier avec les droits administrateur.\nSHA-256 : {1}\n\nInstaller cette mise à jour ?" } },
            { "Update did not complete. A backup remains in Program Files\\TempTray.", new string[] { "Оновлення не завершено. Резервна копія залишилася в Program Files\\TempTray.", "La actualización no se completó. Queda una copia de seguridad en Program Files\\TempTray.", "A atualização não foi concluída. Uma cópia de segurança permanece em Program Files\\TempTray.", "Update nicht abgeschlossen. Eine Sicherung verbleibt in Program Files\\TempTray.", "Mise à jour incomplète. Une sauvegarde subsiste dans Program Files\\TempTray." } },
            { "Update was not installed. The previous version was preserved.", new string[] { "Оновлення не встановлено. Попередню версію збережено.", "No se instaló la actualización. Se conservó la versión anterior.", "A atualização não foi instalada. A versão anterior foi preservada.", "Update nicht installiert. Die vorherige Version wurde beibehalten.", "La mise à jour n’a pas été installée. La version précédente a été conservée." } },
            { "Verified in-app installation is unavailable. Opening the official release page; the current version will remain running.", new string[] { "Перевірене встановлення з програми недоступне. Відкриваємо офіційну сторінку релізу; поточна версія продовжить працювати.", "No hay instalación verificada desde la aplicación. Se abrirá la página oficial de la versión; la versión actual seguirá funcionando.", "A instalação verificada pelo aplicativo está indisponível. A página oficial do lançamento será aberta; a versão atual continuará funcionando.", "Verifizierte Installation in der App nicht verfügbar. Die offizielle Release-Seite wird geöffnet; die aktuelle Version läuft weiter.", "L’installation vérifiée dans l’application est indisponible. La page officielle de la version s’ouvrira ; la version actuelle continuera de fonctionner." } },
        }; // End catalog
    }
}
