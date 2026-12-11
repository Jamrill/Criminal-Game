# Prueba cooperativa de Steam

## Preparación

Ambos equipos deben ejecutar la misma versión del proyecto, tener Steam abierto y usar cuentas distintas. Se utiliza AppID 480 (Spacewar) únicamente para desarrollo; antes de publicar hay que configurar el AppID propio. No hace falta abrir puertos manualmente: el transporte usa Steam Networking Messages y su infraestructura de relay.

Dependencia incorporada: Steamworks.NET 2025.165.0, paquete oficial en `Packages/com.rlabrecque.steamworks.net`, con su licencia. Archivo original SHA256: `E14B92C392EB5D01DE687E5E6163C51D43DDDE53CA97E09CE0BEEC65D8670AA9`.

## Recorrido de prueba entre dos equipos

1. Anfitrión: Cooperativo → Crear partida → nombre del mundo → Crear mundo. También puede cargar un guardado cooperativo existente.
2. En el lobby: confirmar personaje en la primera visita. Es una confirmación provisional; todavía no es un editor de apariencia.
3. Mostrar/ocultar código debe alternar el texto y asteriscos. Copiar debe copiar siempre el código real, incluso oculto.
4. Invitado: Cooperativo → Unirse → pegar código. Confirmar personaje si es su primera visita a ese mundo.
5. El anfitrión puede empezar sin esperar a otros. Comprobar también entrada de invitados con el mundo ya iniciado.
6. Abrir Escape: debe aparecer el código con los mismos controles, sin pausar la simulación de los demás.
7. Comprobar dos personajes, cámaras/UI locales, banco y propiedades de la organización compartidos, efectivo individual.
8. Salir del anfitrión debe cerrar la sesión de los invitados. Solo el anfitrión guarda el mundo.
9. Volver a cargar el mundo con el anfitrión; el invitado usa Última partida. La búsqueda usa identidad del mundo y anfitrión, no el código antiguo.
10. Comprobar máximo de cuatro participantes, rechazo del quinto, código incorrecto, Steam cerrado y desconexión del anfitrión.

El código identifica una sesión abierta, no una contraseña ni un código permanente de guardado. Los lobbies de desarrollo son públicos para permitir localizar la última partida; no compartir códigos con desconocidos. No hay migración de anfitrión.

## Estado de verificación y límites

`CoopValidation.Run` comprueba códigos, fragmentación y reconstrucción de snapshots, límites de tamaño y regresiones de economía/organización. No sustituye una prueba real entre cuentas. El usuario ha aplazado expresamente esa prueba hasta disponer de un amigo.

Los snapshots del mundo los emite el anfitrión. Compras, ingresos bancarios, apodos y operaciones principales de construcción de invitados se solicitan al anfitrión. Los movimientos y equipo del inventario también se validan contra el personaje autenticado; no se admite crear objetos mediante paquetes del cliente. Las impresoras validan identidad única, distancia, nivel y estado en el anfitrión, y la recogida del resultado concede el objeto a un único jugador. Los invitados muestran el estado recibido y no deciden cuándo termina una impresión.

La sincronización completa de todas las interacciones del juego no debe darse por terminada: puertas, pintura y operaciones especiales de edición de suelos requieren cobertura adicional y pruebas de autoridad. Los avatares reciben posición y animación, todavía sin interpolación de movimiento. Esta versión debe tratarse como prueba de integración, no como multijugador listo para publicar.

`CoopMenuPlayValidation.Run` comprueba las pantallas Crear/Unirse en Play y genera `Documentation/CoopJoinPreview.png`. `CoopInventoryValidation.Run` comprueba aislamiento, límites de movimiento, rechazo de objetos inventados, equipo y actualización del inventario. Cuando se ejecuta en Play también comprueba que un objeto recogido no pueda concederse dos veces. Ninguno de estos tests guarda slots del jugador.

Verificación local del 27/11/2026: compilación y `CoopValidation.Run` superados (`COOP_VALIDATION_OK`). Prueba renderizada en Play superada (`COOP_MENU_PLAY_OK`, `COOP_INVENTORY_VALIDATION_OK`), incluyendo distancia a la impresora, trabajo único, cancelación/reinicio, identidad del resultado y recogida sin duplicación. Son pruebas del ejecutor autorizado y del estado local, no tráfico real entre dos cuentas de Steam.
