-- Usuarios y roles para autenticación.

create table if not exists users (
    id            uuid        primary key,
    username      text        not null,
    display_name  text        not null default '',
    role          int         not null default 2,   -- 0 Admin, 1 Supervisor, 2 Operario, 3 Solo lectura
    password_hash text        not null,
    active        boolean     not null default true,
    created_at    timestamptz not null default now()
);

-- Usuario único por nombre (sin distinguir mayúsculas).
create unique index if not exists ux_users_username_lower on users (lower(username));
