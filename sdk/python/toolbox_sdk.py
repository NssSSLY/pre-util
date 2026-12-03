"""Toolbox Python SDK — 单文件、零外部依赖。"""
from __future__ import annotations

import json
import os
import sys
import threading
import traceback
from typing import Any, Callable


class PluginError(Exception):
    def __init__(self, message: str, code: str = "E_INPUT"):
        super().__init__(message)
        self.code = code


class PluginContext:
    def __init__(self, plugin: "ToolboxPlugin", call_id: int, cancel_event: threading.Event):
        self._plugin = plugin
        self._id = call_id
        self._cancel = cancel_event

    @property
    def data_dir(self) -> str:
        return self._plugin.data_dir

    @property
    def temp_dir(self) -> str:
        return self._plugin.temp_dir

    @property
    def canceled(self) -> bool:
        return self._cancel.is_set()

    def check_canceled(self) -> None:
        if self._cancel.is_set():
            raise InterruptedError("已取消")

    def progress(self, percent: float | None, message: str | None = None) -> None:
        self._plugin._notify("progress", {"id": self._id, "percent": percent, "message": message})

    def log(self, text: str, level: str = "info") -> None:
        self._plugin._notify("log", {"id": self._id, "level": level, "text": str(text)})


class ToolboxPlugin:
    def __init__(self) -> None:
        self._actions: dict[str, Callable[[dict[str, Any], PluginContext], Any]] = {}
        self._cancels: dict[int, threading.Event] = {}
        self._write_lock = threading.Lock()
        self._raw_out = sys.stdout
        self.data_dir = os.environ.get("TOOLBOX_DATA_DIR", "")
        self.temp_dir = os.environ.get("TEMP", "")

    def action(self, action_id: str):
        def decorator(fn: Callable[[dict[str, Any], PluginContext], Any]):
            self._actions[action_id] = fn
            return fn
        return decorator

    def _send(self, obj: dict[str, Any]) -> None:
        line = json.dumps(obj, ensure_ascii=False, separators=(",", ":"))
        with self._write_lock:
            self._raw_out.write(line + "\n")
            self._raw_out.flush()

    def _notify(self, method: str, params: dict[str, Any]) -> None:
        self._send({"method": method, "params": params})

    def _respond(self, call_id: int | None, result: Any) -> None:
        self._send({"id": call_id, "result": result})

    def _error(self, call_id: int | None, code: str, message: str) -> None:
        self._send({"id": call_id, "error": {"code": code, "message": message}})

    def _handle_invoke(self, msg: dict[str, Any]) -> None:
        call_id = msg.get("id")
        params = msg.get("params") or {}
        action_id = params.get("action", "")
        args = params.get("args") or {}

        fn = self._actions.get(action_id)
        if fn is None:
            self._error(call_id, "E_UNKNOWN_ACTION", f"未知动作：{action_id}")
            return

        ev = threading.Event()
        if call_id is not None:
            self._cancels[call_id] = ev
        try:
            ctx = PluginContext(self, call_id or 0, ev)
            result = fn(args, ctx)
            self._respond(call_id, result if result is not None else True)
        except InterruptedError:
            self._error(call_id, "E_CANCELED", "已取消")
        except PluginError as ex:
            self._error(call_id, ex.code, str(ex))
        except Exception as ex:
            traceback.print_exc(file=sys.stderr)
            self._error(call_id, "E_INTERNAL", str(ex))
        finally:
            if call_id is not None:
                self._cancels.pop(call_id, None)

    def run(self) -> None:
        # 协议独占原始 stdout；插件里的 print() 重定向到 stderr 作为日志
        sys.stdout = sys.stderr
        for line in sys.stdin:
            line = line.strip()
            if not line:
                continue
            try:
                msg = json.loads(line)
            except json.JSONDecodeError as ex:
                sys.stderr.write(f"无效消息：{ex}\n")
                continue

            method = msg.get("method")
            if method == "initialize":
                params = msg.get("params") or {}
                self.data_dir = params.get("dataDir") or self.data_dir
                self.temp_dir = params.get("tempDir") or self.temp_dir
                self._respond(msg.get("id"), {"ok": True, "protocol": 1})
            elif method == "invoke":
                threading.Thread(target=self._handle_invoke, args=(msg,), daemon=True).start()
            elif method == "cancel":
                cid = (msg.get("params") or {}).get("id")
                if cid in self._cancels:
                    self._cancels[cid].set()
            elif method == "shutdown":
                for ev in self._cancels.values():
                    ev.set()
                return
            elif msg.get("id") is not None:
                self._error(msg.get("id"), "E_UNKNOWN_METHOD", f"未知方法：{method}")


plugin = ToolboxPlugin()


def text_result(value: str) -> dict[str, Any]:
    return {"type": "text", "value": value}


def markdown_result(value: str) -> dict[str, Any]:
    return {"type": "markdown", "value": value}


def files_result(paths: list[str]) -> dict[str, Any]:
    return {"type": "files", "value": paths}


def image_result(path: str) -> dict[str, Any]:
    return {"type": "image", "value": path}


def json_result(value: Any) -> dict[str, Any]:
    return {"type": "json", "value": value}
