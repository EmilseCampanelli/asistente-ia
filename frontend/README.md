# Panel (frontend)

React + Vite + TypeScript estricto, Tailwind y shadcn/ui. Login con Supabase Auth; todo lo demás va por la API.

## Configuración

Copiá `.env.example` a `.env.local` y completá `VITE_API_URL`, `VITE_SUPABASE_URL` y `VITE_SUPABASE_ANON_KEY` (clave pública). Nunca subas `.env.local`.

## Comandos

- `npm run dev`: servidor de desarrollo (http://localhost:5173, el origen que acepta el CORS de la API).
- `npm run build`: chequeo de tipos y build.
- `npm run lint` y `npm test` (Vitest + Testing Library).
