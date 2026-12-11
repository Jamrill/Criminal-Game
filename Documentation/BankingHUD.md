# Efectivo, banco y punto de mira

- Partidas nuevas: 1.000 en mano, 0 en el banco. Las existentes conservan su efectivo; el campo nuevo del banco empieza en 0.
- El efectivo aparece abajo a la derecha, debajo del aviso Comprar/Construir. La tablet muestra el saldo bancario real. Ambos textos respetan español/inglés.
- Cajero provisional en World City, cerca del inicio: posición aproximada (503, 101.02, 504). Acercarse y pulsar Interactuar (E por defecto, reasignable) ingresa todo el efectivo. Controles incluye esta explicación. No admite ingresos a través de paredes, a distancia, repetidos sin saldo ni desbordamientos.
- Los dos saldos se guardan con el guardado normal de la partida. Ingresar no fuerza un autoguardado. Las compras y construcción siguen pagando con efectivo; todavía no hay retiradas.
- Aún no hay sistema de muerte. Cuando se implemente debe llamar a `EconomyService.LoseCashOnDeath()`: elimina únicamente el efectivo y conserva el banco. No se ha simulado ni añadido una muerte del personaje.
- Punto blanco circular de 7 unidades UI en el centro, oculto cuando el cursor está libre para menús/pausa. Se vuelve rojo al apuntar a un collider cuyo objeto o padre tenga `EnemyTarget` activo y hostil; los obstáculos y objetos neutrales lo bloquean. No se han añadido enemigos.

## Prefabs y componentes

- `Assets/Prefabs/Interaction/ATM_Prototype.prefab`: raíz funcional con BankATM, InteractableObject y BoxCollider. Sustituir los hijos visuales (Model_ReplaceWithBlender, Screen, CashSlot, ATM_Label) por el modelo Blender, conservando la raíz; ajustar el collider e InteractionPoint al nuevo modelo. InteractionPoint se usa para comprobar la línea de visión; el aviso aparece encima del objeto.
- `Assets/Prefabs/UI/ATM_Prompt.prefab`: variante del aviso existente; muestra la tecla realmente asignada, sin el icono fijo de E.
- `Assets/Prefabs/UI/ConstructionUI.prefab`: PlayerStatusHUD enlaza CashInHand y CenterDot. El prefab Player hereda esta interfaz.
- `EnemyTarget`: marcar futuros enemigos; desactivar el componente o `hostile` al morir o dejar de ser hostiles.
- No se ha reorganizado ni alterado Meshes/Construction ni Construction/WallMeshes.

## Comprobación

- `BankingHUDSetup.Apply`: creación del prototipo y conexión del HUD; copia previa de prefab y escena en Documentation/BankingHUDBackup. No ejecutar como parte normal del juego.
- `BankingHUDValidation.Run`: economía, serialización JSON, migración, prefabs, obstrucción del punto de mira y alcance del cajero en escena aislada.
- `BankingHUDPlayValidation.Start`: interacción real, refresco de tablet/efectivo, idioma y protección del banco en Play. Usa servicios de Bootstrapper con datos en memoria; no escribe partidas del usuario.
- En batch, Unity no captura físicamente el cursor: la captura visual activa temporalmente el punto y el efectivo; debe revisarse su encuadre con el jugador en Play interactivo.
