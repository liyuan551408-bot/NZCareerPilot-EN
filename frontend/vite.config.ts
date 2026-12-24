import react from '@vitejs/plugin-react'
import tailwindcss from '@tailwindcss/vite'
import { createServer } from 'node:http'
import { defineConfig, type Plugin } from 'vite'

const api = 'http://localhost:5144'

function localLogin(): Plugin {
  return {
    name: 'careerpilot-local-login',
    apply: 'serve',
    configureServer(vite) {
      const main = vite.httpServer
      if (!main) return
      main.once('listening', () => {
        const address = main.address()
        if (!address || typeof address === 'string' || address.port !== 5173)
          return
        if (!['127.0.0.1', '::1'].includes(address.address)) return

        function listen(
          server: ReturnType<typeof createServer>,
          host: string,
          port: number,
        ) {
          server.on('error', (error: NodeJS.ErrnoException) => {
            vite.config.logger.warn(
              `Local listener ${host}:${port} unavailable (${error.code})`,
            )
          })
          main?.once('close', () => server.close())
          server.listen(port, host)
        }
        // Node resolves localhost to only one loopback address on Windows.
        const other = address.address === '::1' ? '127.0.0.1' : '::1'
        listen(createServer(vite.middlewares), other, address.port)

        // Supabase's default development email callback. Never relay tokens.
        for (const host of ['127.0.0.1', '::1']) {
          const callback = createServer((req, res) => {
            const path = req.url?.split('?')[0]
            if (req.method !== 'GET' || (path !== '/' && path !== '/login')) {
              res.writeHead(404).end()
              return
            }
            res
              .writeHead(303, {
                Location: 'http://localhost:5173/login#',
                'Referrer-Policy': 'no-referrer',
                'Cache-Control': 'no-store',
              })
              .end()
          })
          listen(callback, host, 3000)
        }
      })
    },
  }
}

export default defineConfig({
  plugins: [react(), tailwindcss(), localLogin()],
  server: {
    port: 5173,
    strictPort: true,
    proxy: { '/api': api, '/health': api },
  },
})
