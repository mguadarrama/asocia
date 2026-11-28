# 012 · Registro de socios

- **Fase:** 1 · **Módulo:** Members · **Ejecuta:** subagente OpenCode · **Revisa:** orquestador · **Rama:** `task/012-registro-socios`, que sale de `fase-1`
- **Depende de:** 001

## Objetivo

Que la Junta (secretaría) pueda llevar el registro de socios: dar de alta, editar datos, dar de baja, volver a dar de alta, ver el historial e importar la lista de socios que ya tiene la asociación desde un CSV.

## Contexto
- Sección 1 del `AGENTS.md`: alta por solicitud a la Junta; baja voluntaria, por impago o por incumplir los estatutos; los menores no votan ni pueden ser elegidos.
- Sección 4 (RGPD): solo los datos necesarios, y el acceso a los datos de otros socios depende del cargo.
- Entidades `Member` y `MemberHistoryEntry` y políticas `Secretary` y `Board` (tarea 001).

## Alcance

### Hay que hacer
**Permisos**

| Acción | Política |
|---|---|
| Ver la lista y la ficha de un socio | `Board` (el tesorero también la necesita para cobrar cuotas) |
| Alta, edición, baja, reingreso e importación | `Secretary` |

**Lista** (`Pages/Members/Index.cshtml`)
- Búsqueda por nombre, apellidos, número o email.
- Filtro: activos (por defecto), de baja o todos.
- Orden por número de socio.
- Paginación de 50 en 50.
- Exportar la lista filtrada a CSV, con UTF-8 con BOM y separador `;` para que Excel en español la abra bien. Solo con política `Secretary`.

**Ficha** (`Pages/Members/Details.cshtml`): datos, estado (activo, de baja con motivo), si es menor hoy e historial.

**Alta y edición** (`Create`, `Edit`)
- Validaciones: nombre y apellidos obligatorios, email con formato válido y único (normalizado), número de socio único, `JoinedOn` sin ser posterior a hoy y `BirthDate` en el pasado.
- El número de socio se propone automáticamente (el mayor que existe + 1) y se puede cambiar.
- `NationalId`, `Phone`, `Address` y `BirthDate` son opcionales. En el formulario hay un texto de ayuda que recuerda que solo se piden si la asociación los necesita (RGPD).
- Al guardar se añade la entrada de historial `Joined` o `DataChanged`. En `Details` se indica **qué campos** han cambiado, no sus valores, para no copiar datos personales al historial.

**Baja** (`Leave`): fecha y motivo (`LeaveReason`). Cambia el `SecurityStamp`, con lo que el socio pierde la sesión, y añade la entrada de historial `Left`.

**Reingreso** (`Rejoin`): borra `LeftOn` y `LeaveReason`, pide la nueva fecha de alta y añade la entrada de historial `Rejoined`. El número de socio se conserva.

**Importación de CSV** (`Pages/Members/Import.cshtml`)
- Para cargar la lista que ya tiene la asociación.
- Formato documentado en la misma página, con un CSV de ejemplo **inventado** para descargar. Columnas: `MemberNumber;FirstName;LastName;Email;Phone;NationalId;BirthDate;Address;JoinedOn`. Fechas en `dd/MM/yyyy` o `yyyy-MM-dd`, y codificación UTF-8 o Windows-1252, que se detecta.
- Primero se hace una **vista previa** con los errores de cada fila (email repetido, número repetido, fecha que no se entiende…) y no se importa nada hasta confirmar.
- La importación se hace en una sola transacción: o entran todas las filas válidas, o ninguna. Las filas con errores se descartan y se informa de ellas.
- No se usa ninguna librería nueva: el CSV se lee a mano, contemplando comillas y separadores `;` o `,`.

**Menú:** entrada «Socios», con política `Board`.

### No hay que hacer
- Área del socio (fase 3).
- Roles (tarea 010).
- Cuotas (tareas 020 y 021).
- Borrar socios: no existe, solo la baja.

## Ficheros que puede tocar
- `src/Asocia.Core/Members/**` (servicios nuevos; **las entidades no**)
- `src/Asocia.Infrastructure/Members/**`
- `src/Asocia.Web/Pages/Members/**`
- `src/Asocia.Web/Resources/Members/**`
- `src/Asocia.Web/Modules/MembersModule.cs`
- `tests/Asocia.Tests/Members/**`
- `tests/Asocia.E2E/Members/**`

## Ficheros que no puede tocar
Todo lo demás, incluidas las entidades y el `DbContext`. Si falta algún campo, pregunta.

## Criterios de aceptación
1. La secretaria da de alta a «Jordi Vila Roca» con un número propuesto automáticamente, aparece en la lista y su historial muestra `Joined`. *(Playwright)*
2. Un email repetido (aunque cambien mayúsculas o espacios) o un número de socio repetido muestra un error de validación en el formulario, no una excepción. *(integración)*
3. Una baja por impago hace que el socio desaparezca del filtro «activos», cambia el `SecurityStamp` y deja la entrada `Left`. *(integración)*
4. Un reingreso conserva el número de socio y deja la entrada `Rejoined`. *(integración)*
5. El tesorero ve la lista y las fichas, pero no puede dar altas, editar ni dar bajas (403 y sin botones). Un socio sin rol recibe 403 en `/Members`. *(integración + Playwright)*
6. Un CSV con 5 filas válidas y 2 erróneas muestra los 2 errores en la vista previa y, al confirmar, importa las 5. Un CSV en Windows-1252 con acentos se importa bien. *(integración con ficheros inventados en `tests/Asocia.Tests/Fixtures/Members/`)*
7. La exportación a CSV abre bien en Excel: tiene BOM, separador `;` y acentos correctos. *(unitario sobre los bytes generados)*
8. Un socio nacido hace 10 años sale marcado como menor en su ficha. *(integración con `FakeTimeProvider`)*
9. Textos en los dos idiomas.

## Tests que tienen que pasar
Los nuevos en `Asocia.Tests/Members` y `Asocia.E2E/Members`, y todos los que ya existían.

## Al terminar
Lista de comprobación del `docs/tasks/README.md`.
