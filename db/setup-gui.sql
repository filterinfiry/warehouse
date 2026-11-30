-- =============================================================================
--  Gestión de Almacén — script para CLIENTE GRÁFICO (pgAdmin, DBeaver, etc.).
--
--  SQL PURO: sin meta-comandos de psql (\connect, \gexec, \echo, \ir), por eso
--  se puede ejecutar directamente desde un cliente gráfico.
--
--  Crea las tablas + índices y carga los datos de prueba (6 órdenes, 31 líneas).
--  Es IDEMPOTENTE: se puede relanzar.
--
--  ANTES DE EJECUTAR: conéctate a la base de datos destino (p.ej. 'warehouse').
--  NO crea el rol ni la base de datos (CREATE DATABASE no puede ir aquí dentro);
--  si no existen, créalos primero desde el propio cliente.
--
--  Para crear las tablas SIN datos de ejemplo, borra el bloque "DATOS DE
--  EJEMPLO" (desde 'begin;' hasta su 'commit;').
-- =============================================================================

-- ===== TABLAS ================================================================
create table if not exists load_orders (
    id           uuid primary key,
    external_ref text        not null,
    customer     text,
    order_date   date,
    notes        text,
    created_at   timestamptz not null default now(),
    unique (external_ref)
);

create table if not exists load_order_lines (
    id            uuid primary key,
    load_order_id uuid          not null references load_orders(id) on delete cascade,
    external_ref  text,
    product_code  text,
    barcode       text,
    description   text          not null default '',
    quantity      numeric(14,3) not null default 0,
    unit          text
);
create index if not exists ix_load_order_lines_order on load_order_lines(load_order_id);
create index if not exists ix_load_order_lines_barcode on load_order_lines(barcode);

-- Flujo 1: verificación de recepción --------------------------------------
create table if not exists verification_sessions (
    id                   uuid primary key,
    load_order_id        uuid        not null references load_orders(id),
    status               int         not null default 0,
    final_observation    text,
    supervisor_name      text,
    supervisor_signature text,
    carrier_name         text,
    carrier_signature    text,
    created_at           timestamptz not null default now(),
    completed_at         timestamptz
);
create index if not exists ix_verification_sessions_order on verification_sessions(load_order_id);

create table if not exists verification_lines (
    id                      uuid primary key,
    verification_session_id uuid          not null references verification_sessions(id) on delete cascade,
    load_order_line_id      uuid          not null references load_order_lines(id),
    result                  int           not null default 0,
    observation             text,
    product_code            text,
    barcode                 text,
    description             text          not null default '',
    quantity                numeric(14,3) not null default 0,
    unit                    text
);
create index if not exists ix_verification_lines_session on verification_lines(verification_session_id);

-- Flujo 2: preparación de pedido -------------------------------------------
create table if not exists picking_sessions (
    id                 uuid primary key,
    load_order_id      uuid        not null references load_orders(id),
    status             int         not null default 0,
    observation        text,
    preparer_name      text,
    preparer_signature text,
    created_at         timestamptz not null default now(),
    completed_at       timestamptz
);
create index if not exists ix_picking_sessions_order on picking_sessions(load_order_id);

create table if not exists picking_lines (
    id                 uuid primary key,
    picking_session_id uuid          not null references picking_sessions(id) on delete cascade,
    load_order_line_id uuid          not null references load_order_lines(id),
    barcode            text,
    required_quantity  numeric(14,3) not null default 0,
    loaded_quantity    numeric(14,3) not null default 0,
    status             int           not null default 0,
    observation        text,
    product_code       text,
    description        text          not null default '',
    unit               text
);
create index if not exists ix_picking_lines_session on picking_lines(picking_session_id);

-- Ubicaciones: put-away y localización por referencia.
create table if not exists locations (
    id          uuid primary key,
    code        text        not null,
    zone        text,
    description text,
    active      boolean     not null default true,
    created_at  timestamptz not null default now(),
    unique (code)
);
create table if not exists stock_placements (
    id           uuid primary key,
    location_id  uuid          not null references locations(id) on delete cascade,
    product_code text,
    barcode      text,
    description  text          not null default '',
    quantity     numeric(14,3) not null default 0,
    unit         text,
    created_at   timestamptz   not null default now(),
    updated_at   timestamptz   not null default now()
);
create index if not exists ix_stock_placements_location on stock_placements(location_id);
create index if not exists ix_stock_placements_product_code on stock_placements(lower(product_code));
create index if not exists ix_stock_placements_barcode on stock_placements(lower(barcode));
create index if not exists ix_stock_placements_description on stock_placements(lower(description));
create unique index if not exists ux_stock_placements_slot
    on stock_placements(location_id, lower(coalesce(product_code, '')), lower(coalesce(barcode, '')));

-- Registro de migración (para que el migrador de la API no la repita).
create table if not exists schema_migrations (
    id         text primary key,
    applied_at timestamptz not null default now()
);
insert into schema_migrations (id) values ('001_init.sql'), ('002_locations.sql')
on conflict (id) do nothing;

-- ===== DATOS DE EJEMPLO (borra este bloque para dejarla vacía) ===============
begin;

-- Limpieza de datos de ejemplo previos (idempotente; no toca órdenes reales).
delete from verification_lines vl
    using verification_sessions vs, load_orders o
    where vl.verification_session_id = vs.id and vs.load_order_id = o.id
      and o.external_ref like 'OC-2026-1%';
delete from verification_sessions vs
    using load_orders o
    where vs.load_order_id = o.id and o.external_ref like 'OC-2026-1%';
delete from picking_lines pl
    using picking_sessions ps, load_orders o
    where pl.picking_session_id = ps.id and ps.load_order_id = o.id
      and o.external_ref like 'OC-2026-1%';
delete from picking_sessions ps
    using load_orders o
    where ps.load_order_id = o.id and o.external_ref like 'OC-2026-1%';
delete from load_order_lines
    where load_order_id in (select id from load_orders where external_ref like 'OC-2026-1%');
delete from load_orders where external_ref like 'OC-2026-1%';

-- Orden 1 — Alimentación seca (6 líneas)
with o as (
    insert into load_orders (id, external_ref, customer, order_date, notes)
    values (gen_random_uuid(), 'OC-2026-1001', 'Distribuciones García S.L.', date '2026-09-18', 'Entrega puerta 3')
    returning id)
insert into load_order_lines (id, load_order_id, external_ref, product_code, barcode, description, quantity, unit)
select gen_random_uuid(), o.id, v.eref, v.code, v.barcode, v.descr, v.qty, v.unit
from o, (values
    ('L1','REF-100','8410179000015','Aceite de oliva virgen extra 5L', 24::numeric, 'ud'),
    ('L2','REF-101','8410179000022','Harina de trigo 25kg',            10, 'saco'),
    ('L3','REF-102','8410179000039','Azúcar blanco 1kg',              120, 'ud'),
    ('L4','REF-103','8480000123456','Sal marina fina 1kg',             60, 'ud'),
    ('L5','REF-104','8410179000053','Arroz redondo 5kg',               40, 'ud'),
    ('L6','REF-105','8410179000060','Pasta macarrón 500g',            200, 'ud')
) as v(eref, code, barcode, descr, qty, unit);

-- Orden 2 — Bebidas (5 líneas)
with o as (
    insert into load_orders (id, external_ref, customer, order_date, notes)
    values (gen_random_uuid(), 'OC-2026-1002', 'Hostelería del Sur', date '2026-09-18', 'Frío: mantener cadena')
    returning id)
insert into load_order_lines (id, load_order_id, external_ref, product_code, barcode, description, quantity, unit)
select gen_random_uuid(), o.id, v.eref, v.code, v.barcode, v.descr, v.qty, v.unit
from o, (values
    ('L1','REF-200','8412345000019','Pack agua mineral 1.5L x6',   200::numeric, 'pack'),
    ('L2','REF-201','8412345000026','Refresco cola 2L',             90, 'ud'),
    ('L3','REF-202','8412345000033','Cerveza lager 33cl x24',       48, 'caja'),
    ('L4','REF-203','8412345000040','Zumo naranja 1L',             120, 'ud'),
    ('L5','REF-204','8412345000057','Tónica 20cl x6',               60, 'pack')
) as v(eref, code, barcode, descr, qty, unit);

-- Orden 3 — Pedido grande mixto (8 líneas)
with o as (
    insert into load_orders (id, external_ref, customer, order_date, notes)
    values (gen_random_uuid(), 'OC-2026-1003', 'Supermercados Vera', date '2026-09-19', 'Paletizado completo')
    returning id)
insert into load_order_lines (id, load_order_id, external_ref, product_code, barcode, description, quantity, unit)
select gen_random_uuid(), o.id, v.eref, v.code, v.barcode, v.descr, v.qty, v.unit
from o, (values
    ('L1','REF-300','8437000111017','Leche entera 1L x6',          300::numeric, 'pack'),
    ('L2','REF-301','8437000111024','Galletas maría 800g',         150, 'ud'),
    ('L3','REF-302','8437000111031','Café molido 250g',            180, 'ud'),
    ('L4','REF-303','8437000111048','Cacao soluble 1kg',            90, 'ud'),
    ('L5','REF-304','8437000111055','Aceite girasol 1L',           240, 'ud'),
    ('L6','REF-305','8437000111062','Tomate frito 400g x3',        120, 'pack'),
    ('L7','REF-306','8437000111079','Atún claro aceite 3x80g',     160, 'pack'),
    ('L8','REF-307','8437000111086','Papel higiénico 12 rollos',    80, 'paquete')
) as v(eref, code, barcode, descr, qty, unit);

-- Orden 4 — Pedido pequeño (3 líneas)
with o as (
    insert into load_orders (id, external_ref, customer, order_date, notes)
    values (gen_random_uuid(), 'OC-2026-1004', 'Bar Restaurante El Puerto', date '2026-09-18', null)
    returning id)
insert into load_order_lines (id, load_order_id, external_ref, product_code, barcode, description, quantity, unit)
select gen_random_uuid(), o.id, v.eref, v.code, v.barcode, v.descr, v.qty, v.unit
from o, (values
    ('L1','REF-400','8400000000017','Servilletas 100ud',   50::numeric, 'paquete'),
    ('L2','REF-401','8400000000024','Vasos plástico 250ml x50', 20, 'paquete'),
    ('L3','REF-402','8400000000031','Bolsas basura 30L x25',    30, 'rollo')
) as v(eref, code, barcode, descr, qty, unit);

-- Orden 5 — Con kg y sacos, cantidades decimales (4 líneas)
with o as (
    insert into load_orders (id, external_ref, customer, order_date, notes)
    values (gen_random_uuid(), 'OC-2026-1005', 'Panadería La Espiga', date '2026-09-18', 'Peso a granel')
    returning id)
insert into load_order_lines (id, load_order_id, external_ref, product_code, barcode, description, quantity, unit)
select gen_random_uuid(), o.id, v.eref, v.code, v.barcode, v.descr, v.qty, v.unit
from o, (values
    ('L1','REF-500','8411223300018','Harina de fuerza a granel',  125.5::numeric, 'kg'),
    ('L2','REF-501','8411223300025','Levadura fresca 500g',        24,   'ud'),
    ('L3','REF-502','8411223300032','Semillas mixtas 5kg',          8,   'saco'),
    ('L4','REF-503','8411223300049','Azúcar glas 1kg',             40,   'ud')
) as v(eref, code, barcode, descr, qty, unit);

-- Orden 6 — No alimentación / ferretería (5 líneas)
with o as (
    insert into load_orders (id, external_ref, customer, order_date, notes)
    values (gen_random_uuid(), 'OC-2026-1006', 'Ferretería Industrial Lorca', date '2026-09-19', 'Revisar embalaje frágil')
    returning id)
insert into load_order_lines (id, load_order_id, external_ref, product_code, barcode, description, quantity, unit)
select gen_random_uuid(), o.id, v.eref, v.code, v.barcode, v.descr, v.qty, v.unit
from o, (values
    ('L1','REF-600','8433221100011','Tornillo rosca chapa 4.8x38 (500u)', 20::numeric, 'caja'),
    ('L2','REF-601','8433221100028','Taco nylon 8mm (100u)',               30, 'caja'),
    ('L3','REF-602','8433221100035','Cinta aislante 19mm negra',          150, 'ud'),
    ('L4','REF-603','8433221100042','Guantes nitrilo talla L (100u)',      25, 'caja'),
    ('L5','REF-604','8433221100059','Brida nylon 200mm (100u)',            40, 'bolsa')
) as v(eref, code, barcode, descr, qty, unit);

commit;

-- ===== PERMISOS ==============================================================
--  Imprescindible cuando este script se ejecuta desde un cliente gráfico
--  (pgAdmin/DBeaver) conectado como 'postgres' u otro superusuario: en ese caso
--  las tablas quedarían propiedad de ese rol y la API (que conecta como
--  'warehouse') recibiría «42501: permiso denegado a la tabla ...».
--
--  Este bloque pasa la propiedad de las tablas a 'warehouse', le concede todos
--  los permisos y fija los privilegios por defecto para objetos futuros. Es
--  idempotente y no hace nada si el rol 'warehouse' no existe (p.ej. si te
--  conectaste directamente como 'warehouse', en cuyo caso ya es el dueño).
do $$
declare
    t text;
begin
    if not exists (select 1 from pg_roles where rolname = 'warehouse') then
        raise notice 'Rol "warehouse" no existe: se omiten los permisos.';
        return;
    end if;

    foreach t in array array[
        'load_orders', 'load_order_lines',
        'verification_sessions', 'verification_lines',
        'picking_sessions', 'picking_lines',
        'locations', 'stock_placements',
        'schema_migrations'
    ] loop
        execute format('alter table public.%I owner to warehouse;', t);
    end loop;

    grant all on all tables    in schema public to warehouse;
    grant all on all sequences in schema public to warehouse;

    alter default privileges in schema public grant all on tables    to warehouse;
    alter default privileges in schema public grant all on sequences to warehouse;
end $$;
