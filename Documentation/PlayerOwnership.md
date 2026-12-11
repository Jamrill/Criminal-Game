# Datos y UI por jugador

La partida v10 conserva el mundo común y separa los datos personales mediante
`PlayerSaveData.playerId`: efectivo, inventario/equipo, propiedades y apodos.
Las partidas anteriores migran sus datos al ID `host`; los nuevos jugadores
empiezan con 1000 de efectivo, banco vacío e inventario independiente.

`PlayerContext` se inicializa antes del Awake del avatar. Sus servicios de economía
y propiedades están vinculados a su ID. La tablet, HUD, puntero y construcción
resuelven el contexto en su jerarquía. Los personajes remotos no crean UI ni leen
el teclado/ratón local. La cámara sigue al contexto local, no al nombre Player_0.
El cajero y la recogida de objetos resuelven al actor que inició la interacción.

Los inmuebles tienen un solo propietario. Otro jugador puede verlos en la tablet,
pero no comprarlos de nuevo ni construir en ellos. El mundo y las impresoras
siguen siendo compartidos; el menú de pausa sigue siendo común al cliente.

Cada jugador tiene una cuenta bancaria personal. `GrantBankAccess` permite al
propietario conceder acceso y `SelectBankAccount` permite al invitado elegirla.
Compartir acceso no transfiere ni fusiona saldos: las cuentas personales se
conservan y el efectivo sigue siendo individual. Estas operaciones son API interna;
la interfaz de invitaciones bancarias todavía no existe.

## Integración cooperativa pendiente

Esta separación prepara un jugador local por cliente, no pantalla dividida.
No añade transporte de red ni sincronización. El futuro sistema de sesiones debe
proporcionar IDs autenticados y estables a PlayerSpawner/PlayerContext, seleccionar
SaveService.LocalPlayerId antes de generar avatares y validar en el servidor todas
las operaciones económicas, permisos bancarios y modificaciones del mundo.
Nunca debe aceptar el ID declarado por un cliente como autorización.

La entrada y el cursor de Unity siguen siendo únicos por cliente y solo los usa
su avatar local. La UI de las impresoras pertenece a la interacción local; su estado
de producción pertenece al mundo. La pausa global de tiempo necesitará una política
de sesión cuando se incorpore el transporte de red.

Los campos económicos/inventario antiguos de SaveData se conservan únicamente para
leer partidas previas. El código nuevo debe usar los servicios del PlayerContext o
las APIs de SaveService con un playerId explícito. Los perfiles y cuentas se guardan
en el guardado normal de la partida, sin sobrescribir archivos antiguos al compilar.
