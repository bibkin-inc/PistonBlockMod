# PistonBlockMod
UCH-block-by-biba

PistonBlockMod/
├── Plugin.cs                        # Точка входа, регистрация обоих поршней
├── Core/                            # Общая логика для всех поршней
│   ├── PistonController.cs          # Движение, склейка, настройки режима работы
│   └── PistonButtonSensor.cs        # Сенсор кнопок (игроки / снаряды / блоки)
├── Blocks/                          # Сами блоки и их регистрация
│   ├── PistonBlock.cs               # Обычный поршень (срабатывает только от игроков)
│   └── TriggerPistonBlock.cs        # Универсальный поршень (игроки + стрелы + шайбы + физ. объекты)
└── assets/                          # Спрайты (рядом с итоговой .dll в папке плагина!)
    ├── PistonBlock.png              # 100x100 px
    └── TriggerPistonBlock.png       # 100x100 px (например, с красной кнопкой)
